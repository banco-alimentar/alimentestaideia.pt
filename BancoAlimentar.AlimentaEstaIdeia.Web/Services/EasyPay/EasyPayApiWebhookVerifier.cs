// -----------------------------------------------------------------------
// <copyright file="EasyPayApiWebhookVerifier.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Services.EasyPay
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Common;
    using BancoAlimentar.AlimentaEstaIdeia.Common.EasyPay;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Sas.Core;
    using BancoAlimentar.AlimentaEstaIdeia.Sas.Model.Strategy;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Api.Model;
    using Easypay.Rest.Client.Api;
    using Easypay.Rest.Client.Client;
    using Easypay.Rest.Client.Model;
    using Microsoft.ApplicationInsights;
    using Microsoft.ApplicationInsights.DataContracts;
    using Microsoft.AspNetCore.Http;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// Verifies Easypay webhooks by querying the Easypay API (recommended by Easypay documentation).
    /// </summary>
    public class EasyPayApiWebhookVerifier : IEasyPayWebhookVerifier
    {
        private readonly ApplicationDbContext dbContext;
        private readonly IHttpContextAccessor httpContextAccessor;
        private readonly EasyPayApiCredentialsFactory credentialsFactory;
        private readonly IEasyPayProviderApiFactory apiFactory;
        private readonly TelemetryClient telemetryClient;

        /// <summary>
        /// Initializes a new instance of the <see cref="EasyPayApiWebhookVerifier"/> class.
        /// </summary>
        /// <param name="dbContext">Application database context.</param>
        /// <param name="httpContextAccessor">HTTP context accessor.</param>
        /// <param name="credentialsFactory">Easypay credentials factory.</param>
        /// <param name="apiFactory">Easypay provider API factory.</param>
        /// <param name="telemetryClient">Telemetry client.</param>
        public EasyPayApiWebhookVerifier(
            ApplicationDbContext dbContext,
            IHttpContextAccessor httpContextAccessor,
            EasyPayApiCredentialsFactory credentialsFactory,
            IEasyPayProviderApiFactory apiFactory,
            TelemetryClient telemetryClient)
        {
            this.dbContext = dbContext;
            this.httpContextAccessor = httpContextAccessor;
            this.credentialsFactory = credentialsFactory;
            this.apiFactory = apiFactory;
            this.telemetryClient = telemetryClient;
        }

        /// <inheritdoc />
        public async Task<EasyPayWebhookVerificationResult> VerifyTransactionNotificationAsync(
            TransactionNotificationRequest notification,
            CancellationToken cancellationToken = default)
        {
            if (notification?.Transaction == null || string.IsNullOrWhiteSpace(notification.Transaction.Key))
            {
                return EasyPayWebhookVerificationResult.Invalid("missing_transaction");
            }

            var paymentContext = await this.ResolvePaymentContextAsync(notification.Transaction.Key, cancellationToken);
            if (paymentContext.Donation == null)
            {
                return EasyPayWebhookVerificationResult.Invalid("unknown_transaction_key");
            }

            if (notification.Id == default)
            {
                return EasyPayWebhookVerificationResult.Invalid("missing_payment_id");
            }

            InlineObject9 verifiedPayment;
            Dictionary<string, string> lookupProperties = null;
            try
            {
                var tenant = this.httpContextAccessor.HttpContext.GetTenant();
                var config = this.credentialsFactory.CreateConfiguration(tenant, paymentContext.FoodBankId);
                lookupProperties = this.CreateLookupProperties(
                    tenant,
                    paymentContext.FoodBankId,
                    config,
                    "single");
                ISinglePaymentApi api = this.apiFactory.CreateSinglePaymentApi(config);
                verifiedPayment = await api.SingleIdGetAsync(notification.Id, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (ApiException ex)
            {
                this.TrackVerificationFailure(
                    "EasypayApiLookupFailed",
                    notification.Transaction.Key,
                    ex.Message,
                    lookupProperties);
                return EasyPayWebhookVerificationResult.Invalid("easypay_api_lookup_failed");
            }

            if (verifiedPayment == null)
            {
                return EasyPayWebhookVerificationResult.Invalid("easypay_payment_not_found");
            }

            if (verifiedPayment.ResolvePaymentStatus() != SinglePaymentStatus.Paid)
            {
                return EasyPayWebhookVerificationResult.Invalid("easypay_payment_not_paid");
            }

            if (!Guid.TryParse(verifiedPayment.Id, out Guid verifiedPaymentId)
                || verifiedPaymentId != notification.Id)
            {
                return EasyPayWebhookVerificationResult.Invalid("easypay_payment_id_mismatch");
            }

            if (!string.Equals(verifiedPayment.Key, paymentContext.Donation.PublicId.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return EasyPayWebhookVerificationResult.Invalid("merchant_key_mismatch");
            }

            double requested = notification.Transaction.Values?.Requested ?? 0;
            double paid = notification.Transaction.Values?.Paid ?? 0;
            if (!PaymentAmountReconciliation.AmountsMatchDonation(
                paymentContext.Donation.DonationAmount,
                requested,
                paid))
            {
                this.TrackVerificationFailure(
                    "WebhookAmountMismatch",
                    notification.Transaction.Key,
                    $"expected={paymentContext.Donation.DonationAmount}, requested={requested}, paid={paid}");
                return EasyPayWebhookVerificationResult.Invalid("amount_mismatch");
            }

            if (!PaymentAmountReconciliation.ProviderValueMatchesDonation(
                paymentContext.Donation.DonationAmount,
                verifiedPayment.Value))
            {
                return EasyPayWebhookVerificationResult.Invalid("easypay_value_mismatch");
            }

            return EasyPayWebhookVerificationResult.Valid();
        }

        /// <inheritdoc />
        public async Task<EasyPayWebhookVerificationResult> VerifyGenericNotificationAsync(
            NotificationGeneric notification,
            CancellationToken cancellationToken = default)
        {
            if (notification == null || string.IsNullOrWhiteSpace(notification.Key))
            {
                return EasyPayWebhookVerificationResult.Invalid("missing_notification");
            }

            if (notification.Type == NotificationGeneric.TypeEnum.SubscriptionCreate
                || notification.Type == NotificationGeneric.TypeEnum.SubscriptionCapture)
            {
                return await this.VerifySubscriptionGenericNotificationAsync(notification, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (notification.Type != NotificationGeneric.TypeEnum.Capture)
            {
                return EasyPayWebhookVerificationResult.Valid();
            }

            if (!notification.Status.HasValue || notification.Id == default)
            {
                return EasyPayWebhookVerificationResult.Invalid("missing_capture_status_or_id");
            }

            var paymentContext = await this.ResolvePaymentContextAsync(notification.Key, cancellationToken);
            if (paymentContext.Donation == null)
            {
                return EasyPayWebhookVerificationResult.Invalid("unknown_transaction_key");
            }

            if (notification.Id == default)
            {
                return EasyPayWebhookVerificationResult.Invalid("missing_payment_id");
            }

            InlineObject9 verifiedPayment;
            Dictionary<string, string> lookupProperties = null;
            try
            {
                var tenant = this.httpContextAccessor.HttpContext.GetTenant();
                var config = this.credentialsFactory.CreateConfiguration(tenant, paymentContext.FoodBankId);
                lookupProperties = this.CreateLookupProperties(tenant, paymentContext.FoodBankId, config, "single");
                ISinglePaymentApi api = this.apiFactory.CreateSinglePaymentApi(config);
                verifiedPayment = await api.SingleIdGetAsync(notification.Id, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (ApiException ex)
            {
                this.TrackVerificationFailure("EasypayApiLookupFailed", notification.Key, ex.Message, lookupProperties);
                return EasyPayWebhookVerificationResult.Invalid("easypay_api_lookup_failed");
            }

            if (verifiedPayment == null)
            {
                return EasyPayWebhookVerificationResult.Invalid("easypay_payment_not_found");
            }

            SinglePaymentStatus providerStatus = verifiedPayment.ResolvePaymentStatus();
            bool providerStatusMatchesNotification = notification.Status == NotificationGeneric.StatusEnum.Success
                ? providerStatus == SinglePaymentStatus.Paid
                : providerStatus == SinglePaymentStatus.Failed
                    || (providerStatus == SinglePaymentStatus.Error
                        && string.Equals(verifiedPayment.Method?.Status, "error", StringComparison.OrdinalIgnoreCase));
            if (!providerStatusMatchesNotification)
            {
                return EasyPayWebhookVerificationResult.Invalid("easypay_capture_status_mismatch");
            }

            if (!Guid.TryParse(verifiedPayment.Id, out Guid verifiedPaymentId)
                || verifiedPaymentId != notification.Id)
            {
                return EasyPayWebhookVerificationResult.Invalid("easypay_payment_id_mismatch");
            }

            if (!string.Equals(verifiedPayment.Key, paymentContext.Donation.PublicId.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                return EasyPayWebhookVerificationResult.Invalid("merchant_key_mismatch");
            }

            if (!PaymentAmountReconciliation.ProviderValueMatchesDonation(
                paymentContext.Donation.DonationAmount,
                verifiedPayment.Value))
            {
                return EasyPayWebhookVerificationResult.Invalid("easypay_value_mismatch");
            }

            return EasyPayWebhookVerificationResult.Valid();
        }

        private async Task<EasyPayWebhookVerificationResult> VerifySubscriptionGenericNotificationAsync(
            NotificationGeneric notification,
            CancellationToken cancellationToken)
        {
            var subscription = await this.dbContext.Subscriptions
                .AsNoTracking()
                .Include(s => s.InitialDonation)
                .ThenInclude(d => d.FoodBank)
                .Where(s => s.TransactionKey == notification.Key)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (subscription == null)
            {
                return EasyPayWebhookVerificationResult.Invalid("unknown_subscription_key");
            }

            if (subscription.InitialDonation == null)
            {
                return EasyPayWebhookVerificationResult.Invalid("subscription_initial_donation_not_found");
            }

            if (string.IsNullOrWhiteSpace(subscription.EasyPaySubscriptionId)
                || !Guid.TryParse(subscription.EasyPaySubscriptionId, out Guid easyPaySubscriptionId))
            {
                return EasyPayWebhookVerificationResult.Invalid("missing_easypay_subscription_id");
            }

            if (!notification.Status.HasValue)
            {
                return EasyPayWebhookVerificationResult.Invalid("missing_notification_status");
            }

            if (notification.Type == NotificationGeneric.TypeEnum.SubscriptionCreate
                && (notification.Id == default || notification.Id != easyPaySubscriptionId))
            {
                return EasyPayWebhookVerificationResult.Invalid("subscription_id_mismatch");
            }

            Dictionary<string, string> lookupProperties = null;
            try
            {
                var tenant = this.httpContextAccessor.HttpContext.GetTenant();
                int? foodBankId = subscription.InitialDonation?.FoodBank?.Id;
                var config = this.credentialsFactory.CreateConfiguration(tenant, foodBankId);
                lookupProperties = this.CreateLookupProperties(tenant, foodBankId, config, "subscription");
                lookupProperties.Add("EasypaySubscriptionId", easyPaySubscriptionId.ToString());
                lookupProperties.Add("TransactionKey", notification.Key);
                this.telemetryClient.TrackEvent("EasypaySubscriptionReadStarted", lookupProperties);

                ISubscriptionPaymentApi api = this.apiFactory.CreateSubscriptionPaymentApi(config);
                var verified = await api.SubscriptionIdGetAsync(easyPaySubscriptionId, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                if (verified == null)
                {
                    return EasyPayWebhookVerificationResult.Invalid("easypay_subscription_not_found");
                }

                if (!string.Equals(verified.Key, notification.Key, StringComparison.Ordinal))
                {
                    return EasyPayWebhookVerificationResult.Invalid("subscription_key_mismatch");
                }

                if (verified.Id != default && verified.Id != easyPaySubscriptionId)
                {
                    return EasyPayWebhookVerificationResult.Invalid("subscription_id_mismatch");
                }

                var readSucceededProperties = new Dictionary<string, string>(lookupProperties)
                {
                    { "TransactionCount", (verified.Transactions?.Count ?? 0).ToString(CultureInfo.InvariantCulture) },
                };
                this.telemetryClient.TrackEvent("EasypaySubscriptionReadSucceeded", readSucceededProperties);

                if (notification.Type == NotificationGeneric.TypeEnum.SubscriptionCreate)
                {
                    bool subscriptionActive = verified.Method?.Status == SubscriptionIdGet200ResponseMethod.StatusEnum.Active;
                    if (subscriptionActive != (notification.Status == NotificationGeneric.StatusEnum.Success))
                    {
                        return EasyPayWebhookVerificationResult.Invalid("subscription_status_mismatch");
                    }

                    return EasyPayWebhookVerificationResult.Valid();
                }

                if (notification.Type != NotificationGeneric.TypeEnum.SubscriptionCapture)
                {
                    return EasyPayWebhookVerificationResult.Valid();
                }

                if (notification.Id == default)
                {
                    return EasyPayWebhookVerificationResult.Invalid("missing_payment_id");
                }

                if (!DateTime.TryParse(
                        notification.Date,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                        out DateTime captureDate))
                {
                    return EasyPayWebhookVerificationResult.Invalid("invalid_capture_date");
                }

                SubscriptionTransactionMatchResult match = notification.Status == NotificationGeneric.StatusEnum.Success
                    ? EasyPaySubscriptionTransactionSelector.Select(
                        verified,
                        notification.Id,
                        notification.Key,
                        captureDate,
                        subscription.InitialDonation.DonationAmount)
                    : EasyPaySubscriptionTransactionSelector.SelectFailed(
                        verified,
                        notification.Id,
                        notification.Key,
                        notification.Status.Value,
                        captureDate,
                        subscription.InitialDonation.DonationAmount);
                if (!match.IsMatch)
                {
                    var rejectedProperties = new Dictionary<string, string>(lookupProperties)
                    {
                        { "NotificationId", notification.Id.ToString() },
                        { "Reason", match.FailureReason },
                    };
                    this.telemetryClient.TrackEvent(
                        "EasypaySubscriptionTransactionRejected",
                        rejectedProperties);
                    return EasyPayWebhookVerificationResult.Invalid(match.FailureReason);
                }

                var selectedProperties = new Dictionary<string, string>(lookupProperties)
                {
                    { "NotificationId", notification.Id.ToString() },
                    { "EasypayPaymentId", match.Evidence.EasypayPaymentId },
                };
                this.telemetryClient.TrackEvent(
                    "EasypaySubscriptionTransactionSelected",
                    selectedProperties);
                return EasyPayWebhookVerificationResult.Valid(match.Evidence);
            }
            catch (ApiException ex)
            {
                this.TrackVerificationFailure(
                    "EasypaySubscriptionReadFailed",
                    notification.Key,
                    ex.Message,
                    lookupProperties);
                return EasyPayWebhookVerificationResult.Invalid("easypay_subscription_read_failed");
            }
        }

        private async Task<(Donation Donation, int? FoodBankId)> ResolvePaymentContextAsync(
            string transactionKey,
            CancellationToken cancellationToken)
        {
            var payment = await this.dbContext.Payments
                .AsNoTracking()
                .Include(p => p.Donation)
                .ThenInclude(d => d.FoodBank)
                .Where(p => p.TransactionKey == transactionKey)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (payment?.Donation != null)
            {
                return (payment.Donation, payment.Donation.FoodBank?.Id);
            }

            var donation = await this.dbContext.Donations
                .AsNoTracking()
                .Include(d => d.FoodBank)
                .Where(d => d.PaymentList.Any(p => p.TransactionKey == transactionKey))
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            return (donation, donation?.FoodBank?.Id);
        }

        private Dictionary<string, string> CreateLookupProperties(
            BancoAlimentar.AlimentaEstaIdeia.Sas.Model.Tenant tenant,
            int? foodBankId,
            Easypay.Rest.Client.Client.Configuration easypayConfiguration,
            string resource)
        {
            var properties = new Dictionary<string, string>
            {
                { "TenantId", tenant?.Id.ToString(CultureInfo.InvariantCulture) ?? "unknown" },
                { "TenantName", tenant?.Name ?? "unknown" },
                { "TenantPaymentStrategy", tenant?.PaymentStrategy.ToString() ?? "unknown" },
                { "FoodBankId", foodBankId?.ToString(CultureInfo.InvariantCulture) ?? "not_applicable" },
                { "EasypayResource", resource },
                { "EasypayApiHost", GetApiHost(easypayConfiguration?.BasePath) },
                { "EasypayApiPath", GetApiPath(easypayConfiguration?.BasePath) },
                { "EasypayCredentialScope", GetCredentialScope(tenant) },
            };

            if (easypayConfiguration?.ApiKey != null
                && easypayConfiguration.ApiKey.TryGetValue("AccountId", out string accountId))
            {
                properties.Add("EasypayAccountIdSuffix", GetAccountIdSuffix(accountId));
            }

            return properties;
        }

        private void TrackVerificationFailure(
            string eventName,
            string transactionKey,
            string detail,
            IDictionary<string, string> additionalProperties = null)
        {
            var properties = new Dictionary<string, string>
            {
                { "TransactionKey", transactionKey },
                { "Detail", detail },
            };

            if (additionalProperties != null)
            {
                foreach (KeyValuePair<string, string> property in additionalProperties)
                {
                    properties.TryAdd(property.Key, property.Value);
                }
            }

            this.telemetryClient.TrackEvent(
                eventName,
                properties);
        }

        private string GetApiHost(string basePath)
        {
            if (!Uri.TryCreate(basePath, UriKind.Absolute, out Uri apiUri))
            {
                return "unavailable";
            }

            var hostUri = new UriBuilder(apiUri.Scheme, apiUri.Host, apiUri.IsDefaultPort ? -1 : apiUri.Port).Uri;
            return hostUri.GetLeftPart(UriPartial.Authority);
        }

        private string GetApiPath(string basePath)
        {
            return Uri.TryCreate(basePath, UriKind.Absolute, out Uri apiUri)
                ? apiUri.AbsolutePath
                : "unavailable";
        }

        private string GetCredentialScope(BancoAlimentar.AlimentaEstaIdeia.Sas.Model.Tenant tenant)
        {
            return tenant?.PaymentStrategy == PaymentStrategy.SharedPaymentProcessor
                ? "shared"
                : tenant?.PaymentStrategy == PaymentStrategy.IndividualPaymentProcessorPerFoodBank
                    ? "food_bank"
                    : "unknown";
        }

        private string GetAccountIdSuffix(string accountId)
        {
            return !string.IsNullOrWhiteSpace(accountId) && accountId.Length > 4
                ? accountId.Substring(accountId.Length - 4, 4)
                : "masked";
        }
    }
}
