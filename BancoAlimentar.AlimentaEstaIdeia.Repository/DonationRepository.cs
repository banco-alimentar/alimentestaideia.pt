// -----------------------------------------------------------------------
// <copyright file="DonationRepository.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Threading.Tasks;
    using Azure.Data.Tables;
    using BancoAlimentar.AlimentaEstaIdeia.Common;
    using BancoAlimentar.AlimentaEstaIdeia.Common.EasyPay;
    using BancoAlimentar.AlimentaEstaIdeia.Common.Repository.Repository;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Model.Identity;
    using BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel;
    using Easypay.Rest.Client.Model;
    using Microsoft.ApplicationInsights;
    using Microsoft.ApplicationInsights.DataContracts;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Caching.Memory;
    using Microsoft.Extensions.Configuration;

    /// <summary>
    /// Default implementation for the <see cref="Donation"/> repository pattern.
    /// </summary>
    public class DonationRepository : GenericRepository<Donation, ApplicationDbContext>
    {
        private const int MaxPaymentCompletionAttempts = 3;

        private static ConcurrentBag<TotalDonationsResult> totalDonationItems = new ConcurrentBag<TotalDonationsResult>();

        /// <summary>
        /// Initializes a new instance of the <see cref="DonationRepository"/> class.
        /// </summary>
        /// <param name="context"><see cref="ApplicationDbContext"/> instance.</param>
        /// <param name="memoryCache">A reference to the Memory cache system.</param>
        /// <param name="telemetryClient">Telemetry Client.</param>
        public DonationRepository(ApplicationDbContext context, IMemoryCache memoryCache, TelemetryClient telemetryClient)
            : base(context, memoryCache, telemetryClient)
        {
        }

        /// <summary>
        /// Gets the total cash donatino amount.
        /// </summary>
        /// <param name="cashDonation">A reference to the <see cref="ProductCatalogue"/>.</param>
        /// <returns>The total donation for the cash donation.</returns>
        public TotalDonationsResult GetTotalCashDonation(ProductCatalogue cashDonation)
        {
            TotalDonationsResult result = new TotalDonationsResult()
            {
                Cost = cashDonation.Cost,
                Description = cashDonation.Description,
                IconUrl = cashDonation.IconUrl,
                Name = cashDonation.Name,
                Quantity = cashDonation.Quantity,
                UnitOfMeasure = cashDonation.UnitOfMeasure,
                ProductCatalogueId = cashDonation.Id,
            };

            result.Total = this.DbContext.DonationItems
                    .Where(p => p.ProductCatalogue == cashDonation && p.Donation.PaymentStatus == PaymentStatus.Payed)
                    .Sum(p => p.Price);

            return result;
        }

        /// <summary>
        /// Gets total donations sum for all the elements in the product catalogues.
        /// </summary>
        /// <param name="items">The list of <see cref="ProductCatalogue"/> that belong to the current campaign.</param>
        /// <returns>Return a <see cref="TotalDonationsResult"/> list.</returns>
        public List<TotalDonationsResult> GetTotalDonations(IReadOnlyCollection<ProductCatalogue> items)
        {
            List<TotalDonationsResult> result = new List<TotalDonationsResult>();

            foreach (var product in items)
            {
                TotalDonationsResult totalDonationsResult = this.MemoryCache.Get<TotalDonationsResult>($"{nameof(TotalDonationsResult)}-{product.Id}");
                if (totalDonationsResult == null)
                {
                    int sum = this.DbContext.DonationItems
                        .Where(p => p.ProductCatalogue == product && p.Donation.PaymentStatus == PaymentStatus.Payed)
                        .Sum(p => p.Quantity);
                    double total = (product.Quantity ?? 0) * sum;
                    totalDonationsResult = new TotalDonationsResult()
                    {
                        Cost = product.Cost,
                        Description = product.Description,
                        IconUrl = product.IconUrl,
                        Name = product.Name,
                        Quantity = product.Quantity,
                        Total = sum,
                        TotalCost = total,
                        UnitOfMeasure = product.UnitOfMeasure,
                        ProductCatalogueId = product.Id,
                    };

                    this.MemoryCache.Set($"{nameof(TotalDonationsResult)}-{product.Id}", totalDonationsResult, DateTime.UtcNow.AddMinutes(60));
                    totalDonationItems.Add(totalDonationsResult);
                }

                result.Add(totalDonationsResult);
            }

            return result;
        }

        /// <summary>
        /// Gets total donations sum for all the elements in the product catalogues.
        /// </summary>
        /// <param name="items">The list of <see cref="ProductCatalogue"/> that belong to the current campaign.</param>
        /// <param name="foodBankId">The id of the food bank that we want to get the totals.</param>
        /// <returns>Return a <see cref="TotalDonationsResult"/> list.</returns>
        public List<TotalDonationsResult> GetTotalDonationsOfFoodBank(IReadOnlyCollection<ProductCatalogue> items, int foodBankId)
        {
            List<TotalDonationsResult> result = new List<TotalDonationsResult>();

            foreach (var product in items)
            {
                TotalDonationsResult totalDonationsResult = this.MemoryCache.Get<TotalDonationsResult>($"{foodBankId}-{nameof(TotalDonationsResult)}-{product.Id}");
                if (totalDonationsResult == null)
                {
                    int sum = this.DbContext.DonationItems
                        .Where(p => p.ProductCatalogue == product && p.Donation.PaymentStatus == PaymentStatus.Payed && p.Donation.FoodBank.Id == foodBankId)
                        .Sum(p => p.Quantity);
                    double total = (product.Quantity ?? 0) * sum;
                    totalDonationsResult = new TotalDonationsResult()
                    {
                        Cost = product.Cost,
                        Description = product.Description,
                        IconUrl = product.IconUrl,
                        Name = product.Name,
                        Quantity = product.Quantity,
                        Total = sum,
                        TotalCost = total,
                        UnitOfMeasure = product.UnitOfMeasure,
                        ProductCatalogueId = product.Id,
                    };

                    this.MemoryCache.Set($"{foodBankId}-{nameof(TotalDonationsResult)}-{product.Id}", totalDonationsResult, DateTime.UtcNow.AddMinutes(60));
                    totalDonationItems.Add(totalDonationsResult);
                }

                result.Add(totalDonationsResult);
            }

            return result;
        }

        /// <summary>
        /// Associated that donation to the user.
        /// </summary>
        /// <param name="publicDonationId">The public donation id.</param>
        /// <param name="user">A reference to the <see cref="WebUser"/>.</param>
        /// <returns>Returns true if donation is claimed successfully.</returns>
        public bool ClaimDonationToUser(string publicDonationId, WebUser user)
        {
            if (!string.IsNullOrEmpty(publicDonationId) && user != null)
            {
                Guid targetPublicId;
                if (Guid.TryParse(publicDonationId, out targetPublicId))
                {
                    Donation donation = this.DbContext.Donations
                        .Where(p => p.PublicId == targetPublicId)
                        .First();

                    donation.User = user;

                    this.DbContext.SaveChanges();
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Gets the donation id from the public donation id.
        /// </summary>
        /// <param name="publicDonationId">The public donation id.</param>
        /// <returns>The id of the donation.</returns>
        public int GetDonationIdFromPublicId(Guid publicDonationId)
        {
            return this.DbContext.Donations.Where(p => p.PublicId == publicDonationId).Select(p => p.Id).FirstOrDefault();
        }

        /// <summary>
        /// Checks the persisted payment status, independent of any tracked changes.
        /// </summary>
        /// <param name="publicId">Public donation id.</param>
        /// <returns>True if the donation is paid in the database.</returns>
        public bool IsDonationPaid(Guid publicId)
        {
            return this.DbContext.Donations.Any(donation =>
                donation.PublicId == publicId && donation.PaymentStatus == PaymentStatus.Payed);
        }

        /// <summary>
        /// Gets the donation id from the transaction id.
        /// </summary>
        /// <param name="transactionKey">Transaction id.</param>
        /// <returns>Donation id.</returns>
        public int GetDonationIdFromPaymentTransactionId(string transactionKey)
        {
            // TODELETE
            // return this.DbContext.PaymentItems
            //    .Where(p => p.Payment.TransactionKey == transactionKey)
            //    .Select(p => p.Donation.Id)
            //    .FirstOrDefault();
            return this.DbContext.Payments
                .Where(p => p.TransactionKey == transactionKey)
                .Select(p => p.Donation.Id)
                .FirstOrDefault();
        }

        /// <summary>
        /// Find a payment based on the donationId and the type.
        /// </summary>
        /// <typeparam name="TPaymentType">This the payment type class.</typeparam>
        /// <param name="donationId">Donation id.</param>
        /// <returns>A reference to the <see cref="BasePayment"/> specified in the type parameter.</returns>
        public TPaymentType FindPaymentByType<TPaymentType>(int donationId)
            where TPaymentType : BasePayment
        {
            TPaymentType result = default(TPaymentType);

            // TODELETE
            // List<BasePayment> payments = this.DbContext.PaymentItems
            //    .Where(p => p.Donation.Id == donationId)
            //    .Include(p => p.Payment)
            //    .Select(p => p.Payment)
            //    .ToList();
            List<BasePayment> payments = this.DbContext.Payments
                .Where(p => p.Donation.Id == donationId)
                .ToList();

            if (payments != null)
            {
                result = payments.OfType<TPaymentType>().FirstOrDefault();
            }

            return result;
        }

        /// <summary>
        /// Marks a donation as paid and links the confirmed payment in a single update.
        /// </summary>
        /// <param name="donation">Donation being paid.</param>
        /// <param name="payment">Payment that completed successfully.</param>
        /// <param name="requested">Optional requested amount from the provider.</param>
        /// <param name="paid">Optional paid amount from the provider.</param>
        /// <param name="transactionKey">Optional transaction key for telemetry.</param>
        /// <param name="trustProviderPaidStatus">When true, accept a provider-paid signal without stored amounts.</param>
        /// <returns>True when both payment status and confirmed payment were updated.</returns>
        public bool TryCompleteDonationPayment(
            Donation donation,
            BasePayment payment,
            float? requested = null,
            float? paid = null,
            string transactionKey = null,
            bool trustProviderPaidStatus = false)
        {
            if (donation == null || payment == null)
            {
                return false;
            }

            int? confirmedPaymentId = this.GetConfirmedPaymentId(donation);
            bool hasConfirmedPayment = confirmedPaymentId.HasValue || donation.ConfirmedPayment != null;
            bool isConfirmedPayment = this.IsConfirmedPayment(donation, payment, confirmedPaymentId);

            if (hasConfirmedPayment && !isConfirmedPayment)
            {
                this.TelemetryClient.TrackEvent(
                    "DonationConfirmedPaymentConflict",
                    new Dictionary<string, string>
                    {
                        { "DonationId", donation.Id.ToString() },
                        { "ConfirmedPaymentId", confirmedPaymentId?.ToString() ?? donation.ConfirmedPayment?.Id.ToString() ?? string.Empty },
                        { "CandidatePaymentId", payment.Id.ToString() },
                        { "TransactionKey", transactionKey ?? payment.TransactionKey ?? string.Empty },
                    });
                return false;
            }

            if (!DonationPaymentCompletion.CanCompleteDonationPayment(
                    donation,
                    payment,
                    requested,
                    paid,
                    trustProviderPaidStatus))
            {
                if (requested.HasValue && paid.HasValue)
                {
                    this.TelemetryClient.TrackEvent(
                        "WebhookDonationAmountMismatch",
                        new Dictionary<string, string>
                        {
                            { "DonationId", donation.Id.ToString() },
                            { "TransactionKey", transactionKey ?? string.Empty },
                            { "ExpectedAmount", donation.DonationAmount.ToString() },
                            { "Requested", requested.Value.ToString() },
                            { "Paid", paid.Value.ToString() },
                        });
                }

                return false;
            }

            if (donation.PaymentStatus == PaymentStatus.Payed && isConfirmedPayment)
            {
                return true;
            }

            donation.PaymentStatus = PaymentStatus.Payed;
            donation.ConfirmedPayment = payment;
            payment.Donation = donation;
            if (this.DbContext.Entry(donation).State != EntityState.Added)
            {
                this.DbContext.Entry(donation).State = EntityState.Modified;
            }

            return true;
        }

        /// <summary>
        /// Updates a donation from a payment status lookup.
        /// </summary>
        /// <param name="publicId">Public donation id.</param>
        /// <param name="status">Status returned by the payment provider.</param>
        /// <returns>True when the status was applied or did not require a change.</returns>
        /// <typeparam name="TPaymentType">Payment type.</typeparam>
        public bool UpdatePaymentStatus<TPaymentType>(Guid publicId, SinglePaymentStatus status)
            where TPaymentType : BasePayment
        {
            Donation donation = this.DbContext.Donations.Where(p => p.PublicId == publicId).FirstOrDefault();
            if (donation == null)
            {
                return false;
            }

            TPaymentType payment = this.FindPaymentByType<TPaymentType>(donation.Id);
            string transactionKey = payment?.TransactionKey;
            double donationAmount = donation.DonationAmount;
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return this.ApplyPolledPaymentStatus(donation, payment, status);
                }
                catch (DbUpdateConcurrencyException ex) when (
                    attempt < MaxPaymentCompletionAttempts
                    && ex.Entries.Count > 0
                    && ex.Entries.All(entry => ReferenceEquals(entry.Entity, donation) || ReferenceEquals(entry.Entity, payment)))
                {
                    var donationEntry = this.DbContext.Entry(donation);
                    donationEntry.Reload();
                    var paymentEntry = payment == null ? null : this.DbContext.Entry(payment);
                    paymentEntry?.Reload();
                    if (donationEntry.State == EntityState.Detached
                        || donation.PublicId != publicId
                        || Math.Abs(donation.DonationAmount - donationAmount) > 0.000001d
                        || (paymentEntry != null && (paymentEntry.State == EntityState.Detached
                            || paymentEntry.Property<int?>("DonationId").CurrentValue != donation.Id
                            || payment.TransactionKey != transactionKey)))
                    {
                        throw;
                    }

                    this.TelemetryClient.TrackEvent(
                        "EasyPayPaymentStatusConcurrencyRetry",
                        new Dictionary<string, string>
                        {
                            { "DonationId", donation.Id.ToString(CultureInfo.InvariantCulture) },
                            { "PaymentId", payment?.Id.ToString(CultureInfo.InvariantCulture) ?? string.Empty },
                            { "Attempt", attempt.ToString(CultureInfo.InvariantCulture) },
                        });
                }
            }
        }

        /// <summary>
        /// Updated the paypal payment status.
        /// </summary>
        /// <param name="donation">A reference to the <see cref="Donation"/>.</param>
        /// <param name="status">Payment's status.</param>
        /// <param name="token">Paypal token.</param>
        /// <param name="payerId">Paypal payer id.</param>
        /// <returns>Returns true on successfull update.</returns>
        public bool UpdateDonationPaymentId(Donation donation, string status, string token = null, string payerId = null)
        {
            if (donation != null && !string.IsNullOrEmpty(token))
            {
                PayPalPayment paypalPayment = this.DbContext.PayPalPayments
                    .Where(p => p.PayPalPaymentId == token)
                    .FirstOrDefault();

                if (paypalPayment != null)
                {
                    int? linkedDonationId = this.DbContext.Entry(paypalPayment)
                        .Property<int?>("DonationId")
                        .CurrentValue;
                    if (linkedDonationId.HasValue && linkedDonationId.Value != donation.Id)
                    {
                        return false;
                    }
                }

                if (donation.PaymentStatus == PaymentStatus.Payed)
                {
                    if (paypalPayment != null
                        && this.IsConfirmedPayment(
                            donation,
                            paypalPayment,
                            this.GetConfirmedPaymentId(donation)))
                    {
                        return true;
                    }

                    if (!string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase)
                        || (paypalPayment?.Donation != null && paypalPayment.Donation.Id != donation.Id))
                    {
                        return false;
                    }

                    if (paypalPayment == null)
                    {
                        paypalPayment = new PayPalPayment { Created = DateTime.UtcNow };
                        this.DbContext.PayPalPayments.Add(paypalPayment);
                    }

                    paypalPayment.PayPalPaymentId = token;
                    paypalPayment.Status = status;
                    paypalPayment.PayerId = payerId;
                    paypalPayment.Completed = DateTime.UtcNow;
                    paypalPayment.Donation = donation;
                    this.DbContext.SaveChanges();
                    this.TelemetryClient.TrackEvent(
                        "PayPalCaptureRecordedForAlreadyConfirmedDonation",
                        new Dictionary<string, string>
                        {
                            { "DonationId", donation.Id.ToString(CultureInfo.InvariantCulture) },
                            { "ConfirmedPaymentId", this.GetConfirmedPaymentId(donation)?.ToString(CultureInfo.InvariantCulture) ?? donation.ConfirmedPayment?.Id.ToString(CultureInfo.InvariantCulture) ?? string.Empty },
                            { "PaymentId", paypalPayment.Id.ToString(CultureInfo.InvariantCulture) },
                        });
                    return true;
                }

                if (paypalPayment == null)
                {
                    paypalPayment = new PayPalPayment();
                    paypalPayment.Created = DateTime.UtcNow;

                    this.DbContext.PayPalPayments.Add(paypalPayment);
                }

                paypalPayment.PayPalPaymentId = token;
                paypalPayment.Status = status;
                paypalPayment.PayerId = payerId;
                paypalPayment.Donation = donation;

                if (string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase))
                {
                    paypalPayment.Completed = DateTime.UtcNow;
                    if (!this.TryCompleteDonationPayment(
                            donation,
                            paypalPayment,
                            transactionKey: token,
                            trustProviderPaidStatus: true))
                    {
                        return false;
                    }
                }

                // TODELETE
                // if (donation.Payments == null)
                // {
                //    donation.Payments = new List<PaymentItem>();
                // }

                // donation.Payments.Add(new PaymentItem()
                // {
                //    Donation = donation,
                //    Payment = paypalPayment,
                // });
                this.DbContext.SaveChanges();
                return true;
            }

            return false;
        }

        /// <summary>
        /// Update the multibanco payment status.
        /// </summary>
        /// <param name="donation">A reference to the <see cref="Donation"/>.</param>
        /// <param name="easyPayId">EasyPay transaction id.</param>
        /// <param name="transactionKey">Easypay transaction key. Used to update in the future the status of the payment.</param>
        /// <param name="entity">Multibanco entity id.</param>
        /// <param name="reference">Multibanco reference id.</param>
        /// <returns>Returns true on successfull update.</returns>
        public bool UpdateMultiBankPayment(Donation donation, string easyPayId, string transactionKey, string entity, string reference)
        {
            if (donation != null && !string.IsNullOrEmpty(transactionKey))
            {
                donation.ServiceEntity = entity;
                donation.ServiceReference = reference;
                MultiBankPayment multiBankPayment = this.DbContext.MultiBankPayments
                    .Where(p => p.TransactionKey == transactionKey)
                    .FirstOrDefault();

                if (multiBankPayment == null)
                {
                    multiBankPayment = new MultiBankPayment();
                    multiBankPayment.Created = DateTime.UtcNow;
                    multiBankPayment.EasyPayPaymentId = easyPayId;

                    this.DbContext.MultiBankPayments.Add(multiBankPayment);
                }

                multiBankPayment.TransactionKey = transactionKey;
                multiBankPayment.Donation = donation;

                // TODELETE
                // if (donation.Payments == null)
                // {
                //    donation.Payments = new List<PaymentItem>();
                // }

                // donation.Payments.Add(new PaymentItem()
                // {
                //    Donation = donation,
                //    Payment = multiBankPayment,
                // });
                this.DbContext.SaveChanges();
                return true;
            }

            return false;
        }

        /// <summary>
        /// Updated easy pay transaction.
        /// </summary>
        /// <param name="easyPayId">EasyPay Id.</param>
        /// <param name="transactionkey">Our transaction key.</param>
        /// <param name="status">Payment status.</param>
        /// <param name="message">Message.</param>
        /// <returns>Returns the base payment id.</returns>
        public (int BasePaymentId, int DonationId) UpdatePaymentTransaction(string easyPayId, string transactionkey, NotificationGeneric.StatusEnum? status, string message)
        {
            BasePayment payment = this.DbContext.Payments
                .Where(p => p.TransactionKey == transactionkey)
                .FirstOrDefault();
            if (payment == null)
            {
                return (0, 0);
            }

            Donation donation = this.DbContext.Donations
                .Include(p => p.ConfirmedPayment)
                .Where(p => p.PaymentList.Any(q => q.TransactionKey == transactionkey))
                .FirstOrDefault();
            this.TryRestoreDonationStatusFromConfirmedPayment(donation);

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return this.ApplyGenericPaymentNotification(payment, donation, easyPayId, transactionkey, status);
                }
                catch (DbUpdateConcurrencyException ex) when (
                    attempt < MaxPaymentCompletionAttempts
                    && ex.Entries.Count > 0
                    && ex.Entries.All(entry => ReferenceEquals(entry.Entity, donation) || ReferenceEquals(entry.Entity, payment)))
                {
                    this.TelemetryClient.TrackEvent(
                        "EasyPayGenericNotificationConcurrencyConflict",
                        new Dictionary<string, string>
                        {
                            { "TransactionKey", transactionkey ?? string.Empty },
                            { "PaymentId", payment.Id.ToString(CultureInfo.InvariantCulture) },
                            { "Attempt", attempt.ToString(CultureInfo.InvariantCulture) },
                        });

                    if (donation != null)
                    {
                        double previousDonationAmount = donation.DonationAmount;
                        this.DbContext.Entry(donation).Reload();
                        if (Math.Abs(donation.DonationAmount - previousDonationAmount) > 0.000001d)
                        {
                            throw;
                        }
                    }

                    this.DbContext.Entry(payment).Reload();
                    if (this.DbContext.Entry(payment).State == EntityState.Detached
                        || (donation != null && (this.DbContext.Entry(donation).State == EntityState.Detached
                            || this.DbContext.Entry(payment).Property<int?>("DonationId").CurrentValue != donation.Id))
                        || payment.TransactionKey != transactionkey)
                    {
                        throw;
                    }

                    if (donation != null)
                    {
                        int? confirmedPaymentId = this.GetConfirmedPaymentId(donation);
                        if (donation.ConfirmedPayment == null && confirmedPaymentId.HasValue)
                        {
                            var confirmedPayment = this.DbContext.Entry(donation).Reference(value => value.ConfirmedPayment);
                            confirmedPayment.IsLoaded = false;
                            confirmedPayment.Load();
                        }

                        if (donation.ConfirmedPayment?.Id != confirmedPaymentId)
                        {
                            throw;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Create a new MBWay payment.
        /// </summary>
        /// <param name="donation">A reference to the <see cref="Donation"/>.</param>
        /// <param name="easyPayId">EasyPay transaction id.</param>
        /// <param name="transactionKey">Our internal tranaction key.</param>
        /// <param name="alias">Easypay alias for the payment type.</param>
        /// <returns>Returns true after successfull creation of MBWayPayment.</returns>
        public bool CreateMBWayPayment(Donation donation, string easyPayId, string transactionKey, string alias)
        {
            if (donation != null && !string.IsNullOrEmpty(transactionKey))
            {
                MBWayPayment value = new MBWayPayment();

                if (donation.PaymentList == null)
                {
                    donation.PaymentList = new List<BasePayment>();
                }

                donation.PaymentList.Add(value);
                value.Created = DateTime.UtcNow;
                value.Alias = alias;
                value.TransactionKey = transactionKey;
                value.EasyPayPaymentId = easyPayId;
                value.Donation = donation;
                this.DbContext.MBWayPayments.Add(value);
                this.DbContext.SaveChanges();
                return true;
            }

            return false;
        }

        /// <summary>
        /// Create a credit card payment.
        /// </summary>
        /// <param name="donation">A reference to the <see cref="Donation"/>.</param>
        /// <param name="easyPayId">EasyPay transaction id.</param>
        /// <param name="transactionKey">Our internal tranaction key.</param>
        /// <param name="url">The url to redirect the user.</param>
        /// <param name="creationDateTime">DateTime of the credit card payment.</param>
        /// <param name="status">Status for the payment.</param>
        /// <returns>Returns true after successfull creation of payment.</returns>
        public bool CreateCreditCardPaymnet(
            Donation donation,
            string easyPayId,
            string transactionKey,
            string url,
            DateTime creationDateTime,
            string status = null)
        {
            if (donation != null && !string.IsNullOrEmpty(transactionKey))
            {
                CreditCardPayment value = new CreditCardPayment();

                if (donation.PaymentList == null)
                {
                    donation.PaymentList = new List<BasePayment>();
                }

                donation.PaymentList.Add(value);
                value.Created = creationDateTime;
                value.TransactionKey = transactionKey;
                value.Url = url;
                value.EasyPayPaymentId = easyPayId;
                value.Status = status;
                value.Donation = donation;
                this.DbContext.CreditCardPayments.Add(value);
                this.DbContext.SaveChanges();
                return true;
            }

            return false;
        }

        /// <summary>
        /// Complete the credit card payment.
        /// </summary>
        /// <typeparam name="TPaymentType">Type of the payment.</typeparam>
        /// <param name="easyPayId">This is the Easy Pay id for the transaction.</param>
        /// <param name="transactionKey">Our internal tranaction key.</param>
        /// <param name="easypayPaymentTransactionId">This is the inner easypay transaction id.</param>
        /// <param name="transactionDateTime">Datetime for the payment transaction.</param>
        /// <param name="requested">Amount of money requested.</param>
        /// <param name="paid">Amount of money payed.</param>
        /// <param name="fixedFee">Fixed fee for the transaction.</param>
        /// <param name="variableFee">Variable fee for the transaction.</param>
        /// <param name="tax">Tax associated to the transaction.</param>
        /// <param name="transfer">Amount of money trasnfer.</param>
        /// <param name="configuration">Configuration.</param>
        /// <returns>The donation id.</returns>
        public async Task<(int DonationId, int PaymentId)> CompleteEasyPayPaymentAsync<TPaymentType>(
            string easyPayId,
            string transactionKey,
            string easypayPaymentTransactionId,
            DateTime transactionDateTime,
            float requested,
            float paid,
            float fixedFee,
            float variableFee,
            float tax,
            float transfer,
            IConfiguration configuration)
            where TPaymentType : EasyPayWithValuesBaseClass
        {
            int donationId = 0;
            TPaymentType payment = null;
            if (this.IsTransactionKeySubcriptionBased(transactionKey))
            {
                Model.Subscription subscription = this.DbContext.Subscriptions
                    .Include(value => value.InitialDonation)
                    .Where(value => value.TransactionKey == transactionKey)
                    .FirstOrDefault();
                if (subscription?.InitialDonation == null
                    || requested <= 0
                    || paid <= 0
                    || !PaymentAmountReconciliation.AmountsMatchDonation(
                        subscription.InitialDonation.DonationAmount,
                        requested,
                        paid))
                {
                    this.TelemetryClient.TrackEvent(
                        "SubscriptionPaymentRejectedBeforePersistence",
                        new Dictionary<string, string>
                        {
                            { "TransactionKey", transactionKey ?? string.Empty },
                            { "Requested", requested.ToString(CultureInfo.InvariantCulture) },
                            { "Paid", paid.ToString(CultureInfo.InvariantCulture) },
                        });
                    return (0, 0);
                }

                SubscriptionRepository subscriptionRepository = new SubscriptionRepository(
                        this.DbContext,
                        this.MemoryCache,
                        this.TelemetryClient);

                (int subscriptionDonationId, _) = subscriptionRepository.CompleteSubscriptionCapture(
                    new EasyPaySubscriptionPaymentEvidence
                    {
                        EasypayPaymentId = easyPayId,
                        TransactionKey = transactionKey,
                        PaymentDate = transactionDateTime,
                        Requested = (decimal)requested,
                        Paid = (decimal)paid,
                    });

                if (subscriptionDonationId > 0)
                {
                    payment = this.DbContext.Payments
                        .Include(p => p.Donation)
                        .Cast<TPaymentType>()
                        .Where(p =>
                            p.EasyPayPaymentId == easyPayId &&
                            p.TransactionKey == transactionKey)
                        .FirstOrDefault();

                    payment ??= this.DbContext.Payments
                        .Include(p => p.Donation)
                        .Cast<TPaymentType>()
                        .Where(p =>
                            p.TransactionKey == transactionKey &&
                            p.Created.Date == transactionDateTime.Date)
                        .FirstOrDefault();
                }
            }
            else
            {
                payment = this.DbContext.Payments
                    .Cast<TPaymentType>()
                    .Include(p => p.Donation)
                    .Where(p => p.TransactionKey == transactionKey)
                    .FirstOrDefault();

                if (payment != null && payment.Donation == null)
                {
                    // if the payment is not null but the donation is null means that
                    // for whatever reason we are reciving a payment that is not match with a Donation.
                    // This is very bad for us but we don't know why this is happening.
                    // The remedy to this is check the auditing table and try to find the donation id
                    // by looking at the transaction key.
                    SinglePaymentAuditingTableQuery singlePaymentAuditingTableQuery =
                        new SinglePaymentAuditingTableQuery(configuration);
                    TableEntity lostItems = await singlePaymentAuditingTableQuery.GetEntityByTransactionKey(transactionKey);
                    if (lostItems != null)
                    {
                        payment.Donation = this.DbContext.Find<Donation>(int.Parse(lostItems["DonationId"].ToString()));
                        this.DbContext.Entry(payment).State = EntityState.Modified;
                        await this.DbContext.SaveChangesAsync();
                    }
                }

                payment = this.DbContext.Payments
                    .Cast<TPaymentType>()
                    .Include(p => p.Donation)
                    .Where(p => p.TransactionKey == transactionKey)
                    .FirstOrDefault();
            }

            if (payment == null)
            {
                EventTelemetry creditCardPaymentNotFound = new EventTelemetry($"{typeof(TPaymentType).Name}-NotFound");
                creditCardPaymentNotFound.Properties.Add($"{typeof(TPaymentType).Name}TransactionKey", transactionKey);
                creditCardPaymentNotFound.Properties.Add("EasyPayId", easyPayId);
                this.TelemetryClient.TrackEvent(creditCardPaymentNotFound);
                return (0, 0);
            }

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    donationId = await this.ApplyEasyPayPaymentCompletionAsync(
                        payment,
                        easyPayId,
                        transactionKey,
                        requested,
                        paid,
                        fixedFee,
                        variableFee,
                        tax,
                        transfer);
                    return (donationId, payment.Id);
                }
                catch (DbUpdateConcurrencyException ex) when (attempt < MaxPaymentCompletionAttempts)
                {
                    // Another request (MBWay status polling, a duplicate webhook, ...) updated the
                    // donation after we loaded it. Reload the conflicting rows and re-evaluate.
                    this.TelemetryClient.TrackEvent(
                        "EasyPayPaymentCompletionConcurrencyConflict",
                        new Dictionary<string, string>
                        {
                            { "TransactionKey", transactionKey ?? string.Empty },
                            { "PaymentId", payment.Id.ToString(CultureInfo.InvariantCulture) },
                            { "Attempt", attempt.ToString(CultureInfo.InvariantCulture) },
                        });
                    foreach (var entry in ex.Entries)
                    {
                        await entry.ReloadAsync();
                    }

                    await this.DbContext.Entry(payment).ReloadAsync();
                }
            }
        }

        /// <summary>
        /// Gets a reference to the current <see cref="MultiBankPayment"/> for this donation.
        /// </summary>
        /// <param name="donationId">The donation id.</param>
        /// <returns>A reference, if exits, to the <see cref="MultiBankPayment"/>.</returns>
        public MultiBankPayment GetCurrentMultiBankPayment(int donationId)
        {
            MultiBankPayment result = null;

            List<BasePayment> payments = this.DbContext.Payments
                .Where(p => p.Donation.Id == donationId)
                .ToList();
            if (payments != null && payments.Count > 0)
            {
                result = payments
                    .Where(p => p is MultiBankPayment)
                    .Cast<MultiBankPayment>()
                    .FirstOrDefault();
            }

            return result;
        }

        /// <summary>
        /// Gets the full <see cref="Donation"/> object that contains the user and the donation users.
        /// </summary>
        /// <param name="donationId">Donation id.</param>
        /// <returns>A reference to the <see cref="Donation"/>.</returns>
        public Donation GetFullDonationById(int donationId)
        {
            Donation donation = this.DbContext.Donations
                .Where(p => p.Id == donationId)
                .Include(p => p.User)
                .Include(p => p.User.Address)
                .Include(p => p.DonationItems)
                .Include("DonationItems.ProductCatalogue")
                .Include(p => p.FoodBank)
                .Include(p => p.ConfirmedPayment)
                .Include(p => p.PaymentList)
                .Include(p => p.ReferralEntity)
                .FirstOrDefault();

            // Repair older records where a completed payment was stored but the donation status
            // was left waiting. The canonical payment link remains authoritative when present.
            if (donation != null && donation.PaymentStatus != PaymentStatus.Payed)
            {
                BasePayment confirmedPayment = donation.ConfirmedPayment;
                if (confirmedPayment?.Completed.HasValue == true
                    && DonationPaymentCompletion.IsSuccessfulPaymentStatus(confirmedPayment.Status))
                {
                    if (!this.DbContext.Database.IsRelational())
                    {
                        donation.PaymentStatus = PaymentStatus.Payed;
                        this.DbContext.SaveChanges();
                    }
                    else
                    {
                        Guid expectedToken = donation.ConcurrencyToken;
                        Guid newToken = Guid.NewGuid();
                        int updatedRows = this.DbContext.Donations
                            .Where(item => item.Id == donation.Id
                                && item.PaymentStatus != PaymentStatus.Payed
                                && item.ConcurrencyToken == expectedToken)
                            .ExecuteUpdate(setters => setters
                                .SetProperty(item => item.PaymentStatus, PaymentStatus.Payed)
                                .SetProperty(item => item.ConcurrencyToken, newToken));
                        if (updatedRows == 1)
                        {
                            donation.PaymentStatus = PaymentStatus.Payed;
                            donation.ConcurrencyToken = newToken;
                            var entry = this.DbContext.Entry(donation);
                            entry.Property(item => item.PaymentStatus).OriginalValue = PaymentStatus.Payed;
                            entry.Property(item => item.PaymentStatus).IsModified = false;
                            entry.Property(item => item.ConcurrencyToken).OriginalValue = newToken;
                        }
                    }
                }
            }

            return donation;
        }

        /// <summary>
        /// Delete payment from the transaction key.
        /// </summary>
        /// <param name="easypayId">A reference to the transaction key.</param>
        public void DeletePayment(string easypayId)
        {
            BasePayment payment = this.DbContext.MultiBankPayments
                .Where(p => p.EasyPayPaymentId == easypayId)
                .FirstOrDefault();

            if (payment == null)
            {
                payment = this.DbContext.MBWayPayments
                    .Where(p => p.EasyPayPaymentId == easypayId)
                    .FirstOrDefault();
            }

            if (payment != null)
            {
                this.DbContext.Entry(payment).State = EntityState.Deleted;
                this.DbContext.SaveChanges();
            }
        }

        /// <summary>
        /// Gets the list of payments for the donation id.
        /// </summary>
        /// <param name="donationId">Donation id.</param>
        /// <returns>A list of payments associated to this donation id.</returns>
        public List<BasePayment> GetPaymentsForDonation(int donationId)
        {
            return this.DbContext.Payments
                .Where(p => p.Donation.Id == donationId)
                .ToList();
        }

        /// <summary>
        /// Get all the user donations in time.
        /// </summary>
        /// <param name="userId">A reference to the user id.</param>
        /// <returns>A <see cref="List{Donation}"/> of donations.</returns>
        public List<Donation> GetUserDonation(string userId)
        {
            return this.DbContext.Donations
                .Include(p => p.DonationItems)
                .Include(p => p.FoodBank)
                .Include(p => p.ConfirmedPayment)
                .Include(p => p.PaymentList)
                .Where(p => p.User.Id == userId)
                .OrderByDescending(p => p.DonationDate)
                .ToList();
        }

        /// <summary>
        /// Gets all donations for the user donation history table.
        /// </summary>
        /// <param name="userId">A reference to the user id.</param>
        /// <returns>Donations ordered by date descending.</returns>
        public List<Donation> GetUserDonationHistory(string userId)
        {
            return this.GetUserDonationHistoryQuery(userId).ToList();
        }

        /// <summary>
        /// Gets the number of donations shown in the user donation history.
        /// </summary>
        /// <param name="userId">A reference to the user id.</param>
        /// <param name="search">Optional search term.</param>
        /// <returns>The total number of history rows.</returns>
        public int GetUserDonationHistoryCount(string userId, string search = null)
        {
            return this.ApplyUserDonationHistorySearch(this.GetUserDonationHistoryBaseQuery(userId), search).Count();
        }

        /// <summary>
        /// Gets a page of donations for the user donation history.
        /// </summary>
        /// <param name="userId">A reference to the user id.</param>
        /// <param name="skip">The number of rows to skip.</param>
        /// <param name="take">The page size.</param>
        /// <param name="search">Optional search term.</param>
        /// <param name="sortColumn">The data table column index to sort by.</param>
        /// <param name="sortDirection">The sort direction.</param>
        /// <returns>A page of donations.</returns>
        public List<Donation> GetUserDonationHistoryPaged(
            string userId,
            int skip,
            int take,
            string search = null,
            int sortColumn = 1,
            string sortDirection = "desc")
        {
            var query = this.ApplyUserDonationHistorySearch(this.GetUserDonationHistoryQuery(userId), search);
            query = this.ApplyUserDonationHistorySort(query, sortColumn, sortDirection);

            return query
                .Skip(skip)
                .Take(take)
                .ToList();
        }

        /// <summary>
        /// Get the total ammount donated by a user.
        /// </summary>
        /// <param name="userId">the user id.</param>
        /// <returns>Total Ammount donated.</returns>
        public (double Total, int Count, DateTime FirstDate) GetTotalUserDonations(string userId)
        {
            var summary = this.DbContext.Donations
                .Where(p => p.User.Id == userId && p.PaymentStatus == PaymentStatus.Payed)
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Total = g.Sum(p => p.DonationAmount),
                    Count = g.Count(),
                    FirstDate = g.Min(p => p.DonationDate),
                })
                .SingleOrDefault();

            if (summary == null || summary.Count == 0)
            {
                return (0, 0, DateTime.Now);
            }

            return (summary.Total, summary.Count, summary.FirstDate);
        }

        /// <summary>
        /// Determines whether a user has completed at least one donation.
        /// </summary>
        /// <param name="userId">The user id.</param>
        /// <returns><see langword="true"/> when the user has a paid donation; otherwise, <see langword="false"/>.</returns>
        public bool HasCompletedDonation(string userId)
        {
            return this.DbContext.Donations.Any(
                p => p.User.Id == userId && p.PaymentStatus == PaymentStatus.Payed);
        }

        /// <summary>
        /// Gets payment type.
        /// </summary>
        /// <param name="payment">A reference to the base class <see cref="BasePayment"/>.</param>
        /// <returns>The payment type.</returns>
        public PaymentType GetPaymentType(BasePayment payment)
        {
            PaymentType result = PaymentType.None;

            if (payment != null)
            {
                if (payment is PayPalPayment)
                {
                    result = PaymentType.Paypal;
                }
                else if (payment is CreditCardPayment)
                {
                    result = PaymentType.CreditCard;
                }
                else if (payment is MBWayPayment)
                {
                    result = PaymentType.MBWay;
                }
                else if (payment is MultiBankPayment)
                {
                    result = PaymentType.MultiBanco;
                }
            }

            return result;
        }

        /// <summary>
        /// Gets a human readable name of the type of payment.
        /// </summary>
        /// <param name="payment">The type of payment.</param>
        /// <returns>the name of the payment method in human readable format.</returns>
        public string GetPaymentHumanName(BasePayment payment)
        {
            if (payment != null)
            {
                if (payment is PayPalPayment)
                {
                    return "Paypal";
                }
                else if (payment is CreditCardPayment)
                {
                    return "Cartão de Crédito";
                }
                else if (payment is MBWayPayment)
                {
                    return "MBWay";
                }
                else if (payment is MultiBankPayment)
                {
                    return "Multibanco";
                }
            }

            return "desconhecido";
        }

        /// <summary>
        /// Invalidate the memory cache for the total donation.
        /// </summary>
        public void InvalidateTotalCache()
        {
            foreach (var item in totalDonationItems)
            {
                this.MemoryCache.Remove($"{nameof(TotalDonationsResult)}-{item.ProductCatalogueId}");
            }
        }

        /// <summary>
        /// Checks if the the transaction key is part of a subscription.
        /// This is being used when completing a credit card payment.
        /// </summary>
        /// <param name="transactionKey">Transaction key.</param>
        /// <returns>True if the transaction key is being used by a subscription, false otherwise.</returns>
        public bool IsTransactionKeySubcriptionBased(string transactionKey)
        {
            bool result = false;

            if (!string.IsNullOrEmpty(transactionKey))
            {
                result = this.DbContext.Subscriptions
                    .Where(p => p.TransactionKey == transactionKey)
                    .Count() > 0;
            }

            return result;
        }

        /// <summary>
        /// Delete the donation and the donation items and other payments associated to this.
        /// </summary>
        /// <param name="donationId">Donation id.</param>
        public void DeleteDonation(int donationId)
        {
            Donation donation = this.GetFullDonationById(donationId);
            if (donation == null)
            {
                return;
            }

            List<SubscriptionDonations> subscriptionDonations = this.DbContext.SubscriptionDonations
                .Where(sd => EF.Property<int?>(sd, "DonationId") == donationId)
                .ToList();
            if (subscriptionDonations.Count > 0)
            {
                this.DbContext.SubscriptionDonations.RemoveRange(subscriptionDonations);
            }

            List<Model.Subscription> subscriptionsWithInitialDonation = this.DbContext.Subscriptions
                .Where(s => EF.Property<int?>(s, "InitialDonationId") == donationId)
                .ToList();
            foreach (Model.Subscription subscription in subscriptionsWithInitialDonation)
            {
                subscription.InitialDonation = null;
            }

            donation.ConfirmedPayment = null;

            List<BasePayment> payments = this.DbContext.Payments
                .Where(p => EF.Property<int?>(p, "DonationId") == donationId)
                .ToList();
            foreach (BasePayment payment in payments)
            {
                this.DbContext.Entry(payment).State = EntityState.Deleted;
            }

            this.DbContext.Entry(donation).State = EntityState.Deleted;
            this.DbContext.SaveChanges();
        }

        /// <summary>
        /// Gets the donation id from the EasyPay transaction id.
        /// </summary>
        /// <param name="value">EasyPay Transaction id.</param>
        /// <returns>Donation id.</returns>
        public int GetDonationByTransactionKey(Guid value)
        {
            return this.DbContext.Payments
                .Where(p => p.TransactionKey == value.ToString())
                .Select(p => p.Donation.Id)
                .FirstOrDefault();
        }

        /// <summary>
        /// Clone the donation.
        /// </summary>
        /// <param name="donation">The donation to copy from.</param>
        /// <returns>A newly create donation that can be inserted in the database.</returns>
        public Donation CloneDonation(Donation donation)
        {
            Donation newDonation = new Donation()
            {
                DonationAmount = donation.DonationAmount,
                FoodBank = donation.FoodBank,
                Nif = donation.Nif,
                PaymentStatus = PaymentStatus.WaitingPayment,
                ReferralEntity = donation.ReferralEntity,
                PublicId = Guid.NewGuid(),
                DonationDate = DateTime.UtcNow,
                DonationItems = new List<DonationItem>(),
                User = donation.User,
                WantsReceipt = true,
                CampaignId = donation.CampaignId,
            };

            foreach (var donationItem in donation.DonationItems)
            {
                newDonation.DonationItems.Add(new DonationItem()
                {
                    Donation = newDonation,
                    Price = donationItem.Price,
                    Quantity = donationItem.Quantity,
                    ProductCatalogue = donationItem.ProductCatalogue,
                });
            }

            return newDonation;
        }

        /// <summary>
        /// Returns true when the donation already has a successful payment and should not be cloned.
        /// </summary>
        /// <param name="donation">Donation being evaluated.</param>
        /// <param name="payments">Existing payments for the donation.</param>
        /// <returns>True when a payment can complete the donation without cloning.</returns>
        public bool HasSuccessfulPayment(Donation donation, IList<BasePayment> payments)
        {
            if (donation == null || payments == null || payments.Count == 0)
            {
                return false;
            }

            return payments.Any(payment =>
                DonationPaymentCompletion.CanCompleteDonationPayment(donation, payment, null, null)
                || (payment.Completed.HasValue
                    && DonationPaymentCompletion.IsSuccessfulPaymentStatus(payment.Status)));
        }

        /// <summary>
        /// Completes a donation from an existing successful payment when fields are out of sync.
        /// </summary>
        /// <param name="donation">Donation to repair.</param>
        /// <param name="payments">Existing payments for the donation.</param>
        /// <returns>True when the donation was marked paid.</returns>
        public bool TryCompleteDonationFromExistingPayment(Donation donation, IList<BasePayment> payments)
        {
            if (donation == null || payments == null)
            {
                return false;
            }

            BasePayment successfulPayment = payments.FirstOrDefault(payment =>
                DonationPaymentCompletion.CanCompleteDonationPayment(donation, payment, null, null)
                || (payment.Completed.HasValue
                    && DonationPaymentCompletion.IsSuccessfulPaymentStatus(payment.Status)));

            if (successfulPayment == null)
            {
                return false;
            }

            if (this.TryCompleteDonationPayment(donation, successfulPayment))
            {
                this.DbContext.SaveChanges();
                return true;
            }

            return false;
        }

        private static void ApplyEasyPayProviderValues(
            EasyPayWithValuesBaseClass payment,
            string easyPayId,
            float requested,
            float paid,
            float fixedFee,
            float variableFee,
            float tax,
            float transfer)
        {
            payment.EasyPayPaymentId = easyPayId;
            payment.Requested = requested;
            payment.Paid = paid;
            payment.FixedFee = fixedFee;
            payment.VariableFee = variableFee;
            payment.Tax = tax;
            payment.Transfer = transfer;
        }

        private bool ApplyPolledPaymentStatus(Donation donation, BasePayment payment, SinglePaymentStatus status)
        {
            if (this.TryRestoreDonationStatusFromConfirmedPayment(donation))
            {
                return true;
            }

            bool wasPaid = donation.PaymentStatus == PaymentStatus.Payed;
            bool isSuccessfulStatus = status == SinglePaymentStatus.Paid || status == SinglePaymentStatus.Authorised;
            if (wasPaid && !isSuccessfulStatus)
            {
                return true;
            }

            if (isSuccessfulStatus)
            {
                if (payment == null)
                {
                    return false;
                }

                int? confirmedPaymentId = this.GetConfirmedPaymentId(donation);
                if ((!confirmedPaymentId.HasValue && donation.ConfirmedPayment == null)
                    || this.IsConfirmedPayment(donation, payment, confirmedPaymentId))
                {
                    DonationPaymentCompletion.EnsureEasyPayAmountsFromDonation(donation, payment);
                }

                if (!this.TryCompleteDonationPayment(donation, payment, trustProviderPaidStatus: true))
                {
                    return false;
                }

                if (wasPaid)
                {
                    return true;
                }

                payment.Status = status.ToString();
            }
            else if (status == SinglePaymentStatus.Failed || status == SinglePaymentStatus.Pending)
            {
                donation.PaymentStatus = status == SinglePaymentStatus.Failed
                    ? PaymentStatus.ErrorPayment
                    : PaymentStatus.WaitingPayment;
                if (payment != null)
                {
                    payment.Status = status.ToString();
                }
            }

            if (payment != null && this.DbContext.Entry(payment).State == EntityState.Modified)
            {
                // A payment-only change must still check whether the donation was concurrently confirmed.
                this.DbContext.Entry(donation).Property(value => value.ConcurrencyToken).IsModified = true;
            }

            this.DbContext.SaveChanges();
            return true;
        }

        private bool TryRestoreDonationStatusFromConfirmedPayment(Donation donation)
        {
            if (donation == null || donation.PaymentStatus == PaymentStatus.Payed)
            {
                return false;
            }

            BasePayment confirmedPayment = donation.ConfirmedPayment;
            if (confirmedPayment == null)
            {
                int? confirmedPaymentId = this.GetConfirmedPaymentId(donation);
                if (confirmedPaymentId.HasValue)
                {
                    confirmedPayment = this.DbContext.Payments
                        .FirstOrDefault(payment => payment.Id == confirmedPaymentId.Value);
                    donation.ConfirmedPayment = confirmedPayment;
                }
            }

            if (confirmedPayment?.Completed.HasValue != true
                || !DonationPaymentCompletion.IsSuccessfulPaymentStatus(confirmedPayment.Status))
            {
                return false;
            }

            if (!this.TryCompleteDonationPayment(donation, confirmedPayment, trustProviderPaidStatus: true))
            {
                return false;
            }

            this.DbContext.SaveChanges();
            this.TelemetryClient.TrackEvent(
                "DonationPaymentStatusRestoredFromConfirmedPayment",
                new Dictionary<string, string>
                {
                    { "DonationId", donation.Id.ToString(CultureInfo.InvariantCulture) },
                    { "ConfirmedPaymentId", confirmedPayment.Id.ToString(CultureInfo.InvariantCulture) },
                });
            return true;
        }

        private (int BasePaymentId, int DonationId) ApplyGenericPaymentNotification(
            BasePayment payment,
            Donation donation,
            string easyPayId,
            string transactionKey,
            NotificationGeneric.StatusEnum? status)
        {
            bool donationPayed = false;
            if (donation != null)
            {
                switch (status)
                {
                    case NotificationGeneric.StatusEnum.Failed:
                        if (donation.PaymentStatus == PaymentStatus.Payed)
                        {
                            this.TelemetryClient.TrackEvent(
                                "PayedDonation-To-Failed-Payment-Try",
                                new Dictionary<string, string>
                                {
                                    { "DonationId", donation.Id.ToString() },
                                    { "EasyPayId", easyPayId },
                                    { "TransactionKey", transactionKey },
                                    { "BasePaymentId", payment.Id.ToString() },
                                    { "Message", "The donation already has a Payed status but it was trying to set to Failed by EasyPay. Cancelling this." },
                                });
                        }
                        else
                        {
                            payment.Status = status.ToString();
                            donation.PaymentStatus = PaymentStatus.ErrorPayment;
                        }

                        break;

                    case NotificationGeneric.StatusEnum.Success:
                        int? confirmedPaymentId = this.GetConfirmedPaymentId(donation);
                        if ((confirmedPaymentId.HasValue || donation.ConfirmedPayment != null)
                            && !this.IsConfirmedPayment(donation, payment, confirmedPaymentId))
                        {
                            if (!this.IsTransactionKeySubcriptionBased(transactionKey))
                            {
                                DonationPaymentCompletion.EnsureEasyPayAmountsFromDonation(donation, payment);
                            }

                            DonationPaymentCompletion.MarkSuccessfulEasyPayPayment(payment);
                            this.TelemetryClient.TrackEvent(
                                "EasyPayCaptureRecordedForAlreadyConfirmedDonation",
                                new Dictionary<string, string>
                                {
                                    { "DonationId", donation.Id.ToString(CultureInfo.InvariantCulture) },
                                    { "ConfirmedPaymentId", confirmedPaymentId?.ToString(CultureInfo.InvariantCulture) ?? donation.ConfirmedPayment?.Id.ToString(CultureInfo.InvariantCulture) ?? string.Empty },
                                    { "PaymentId", payment.Id.ToString(CultureInfo.InvariantCulture) },
                                    { "EasyPayId", easyPayId ?? string.Empty },
                                    { "TransactionKey", transactionKey ?? string.Empty },
                                });

                            break;
                        }

                        if (this.IsTransactionKeySubcriptionBased(transactionKey)
                            && payment is EasyPayWithValuesBaseClass subscriptionPayment
                            && (subscriptionPayment.Requested <= 0 || subscriptionPayment.Paid <= 0))
                        {
                            break;
                        }

                        if (!this.IsTransactionKeySubcriptionBased(transactionKey))
                        {
                            DonationPaymentCompletion.EnsureEasyPayAmountsFromDonation(donation, payment);
                        }

                        if (!this.TryCompleteDonationPayment(
                                donation,
                                payment,
                                transactionKey: transactionKey,
                                trustProviderPaidStatus: true))
                        {
                            break;
                        }

                        payment.Status = status.ToString();
                        DonationPaymentCompletion.MarkSuccessfulEasyPayPayment(payment);
                        donationPayed = true;
                        break;

                    default:
                        if (donation.PaymentStatus != PaymentStatus.Payed)
                        {
                            payment.Status = status.ToString();
                        }

                        break;
                }

                this.DbContext.ChangeTracker.DetectChanges();
                if (this.DbContext.Entry(payment).State == EntityState.Modified)
                {
                    this.DbContext.Entry(donation).Property(value => value.ConcurrencyToken).IsModified = true;
                }
            }
            else
            {
                this.TelemetryClient.TrackEvent(
                    "UpdatePaymentTransaction-Donation-Is-Null",
                    new Dictionary<string, string>
                    {
                        { "EasyPayId", easyPayId },
                        { "TransactionKey", transactionKey },
                        { "BasePaymentId", payment.Id.ToString() },
                        { "Message", $"The transaction key {transactionKey} was found for the BasePaymentId {payment.Id} but not for a donation. So it's null." },
                    });
            }

            this.DbContext.SaveChanges();
            if (donationPayed)
            {
                this.TelemetryClient.TrackEvent(
                    "UpdatePaymentTransaction-Donation-Payed",
                    new Dictionary<string, string>
                    {
                        { "EasyPayId", easyPayId },
                        { "TransactionKey", transactionKey },
                        { "BasePaymentId", payment.Id.ToString() },
                        { "DonationId", donation.Id.ToString() },
                        { "PaymentStatus", donation.PaymentStatus.ToString() },
                        { "Message", "EasyPay Generic Notification status changed." },
                    });
            }

            return (payment.Id, donation?.Id ?? 0);
        }

        private async Task<int> ApplyEasyPayPaymentCompletionAsync<TPaymentType>(
            TPaymentType payment,
            string easyPayId,
            string transactionKey,
            float requested,
            float paid,
            float fixedFee,
            float variableFee,
            float tax,
            float transfer)
            where TPaymentType : EasyPayWithValuesBaseClass
        {
            int donationId = 0;
            if (payment.Donation == null)
            {
                // if the donation is null, we need to find it by the transaction key in the payment list.
                payment.Donation = this.DbContext.Donations
                    .Where(p => p.PaymentList.Any(q => q.TransactionKey == transactionKey))
                    .FirstOrDefault();
            }

            if (payment.Donation != null)
            {
                this.TryRestoreDonationStatusFromConfirmedPayment(payment.Donation);
                donationId = payment.Donation.Id;
                bool paymentWasAlreadyConfirmed = payment.Donation.PaymentStatus == PaymentStatus.Payed
                    && this.IsConfirmedPayment(
                        payment.Donation,
                        payment,
                        this.GetConfirmedPaymentId(payment.Donation));
                if (!this.TryCompleteDonationPayment(
                    payment.Donation,
                    payment,
                    requested,
                    paid,
                    transactionKey))
                {
                    if (payment.Donation.PaymentStatus == PaymentStatus.Payed
                        && !this.IsConfirmedPayment(
                            payment.Donation,
                            payment,
                            this.GetConfirmedPaymentId(payment.Donation)))
                    {
                        if (!DonationPaymentCompletion.CanCompleteDonationPayment(
                            payment.Donation,
                            payment,
                            requested,
                            paid))
                        {
                            this.TelemetryClient.TrackEvent(
                                "EasyPayDuplicateCaptureAmountMismatch",
                                new Dictionary<string, string>
                                {
                                    { "DonationId", donationId.ToString(CultureInfo.InvariantCulture) },
                                    { "PaymentId", payment.Id.ToString(CultureInfo.InvariantCulture) },
                                    { "ExpectedAmount", payment.Donation.DonationAmount.ToString(CultureInfo.InvariantCulture) },
                                });
                            return 0;
                        }

                        // This is a real second provider capture. Record its provider values and
                        // acknowledge it without replacing the donation's canonical payment.
                        ApplyEasyPayProviderValues(payment, easyPayId, requested, paid, fixedFee, variableFee, tax, transfer);
                        DonationPaymentCompletion.MarkSuccessfulEasyPayPayment(payment);
                        this.TelemetryClient.TrackEvent(
                            "EasyPayCaptureRecordedForAlreadyConfirmedDonation",
                            new Dictionary<string, string>
                            {
                                { "DonationId", donationId.ToString(CultureInfo.InvariantCulture) },
                                { "ConfirmedPaymentId", this.GetConfirmedPaymentId(payment.Donation)?.ToString(CultureInfo.InvariantCulture) ?? payment.Donation.ConfirmedPayment?.Id.ToString(CultureInfo.InvariantCulture) ?? string.Empty },
                                { "PaymentId", payment.Id.ToString(CultureInfo.InvariantCulture) },
                                { "EasyPayId", easyPayId ?? string.Empty },
                            });
                        await this.DbContext.SaveChangesAsync();
                        return donationId;
                    }

                    return 0;
                }

                if (paymentWasAlreadyConfirmed)
                {
                    // The payment lookup verifies the id, status, merchant key and amount, but not
                    // the callback's fee fields. Only claim an empty id and preserve stored values.
                    if (string.IsNullOrEmpty(payment.EasyPayPaymentId))
                    {
                        payment.EasyPayPaymentId = easyPayId;
                        this.DbContext.Entry(payment.Donation)
                            .Property(donation => donation.ConcurrencyToken)
                            .IsModified = true;
                        DonationPaymentCompletion.MarkSuccessfulEasyPayPayment(payment);
                        await this.DbContext.SaveChangesAsync();
                    }
                    else if (!string.Equals(
                        payment.EasyPayPaymentId,
                        easyPayId,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            $"EasyPay capture {easyPayId} conflicts with payment {payment.Id}'s recorded provider id.");
                    }

                    return donationId;
                }
            }
            else
            {
                EventTelemetry donationNotFound = new EventTelemetry($"Donation-{typeof(TPaymentType).Name}-NotFound");
                donationNotFound.Properties.Add($"{typeof(TPaymentType).Name}TransactionKey", transactionKey);
                donationNotFound.Properties.Add("PaymentId", payment.Id.ToString());
                this.TelemetryClient.TrackEvent(donationNotFound);
            }

            ApplyEasyPayProviderValues(payment, easyPayId, requested, paid, fixedFee, variableFee, tax, transfer);
            if (donationId > 0)
            {
                DonationPaymentCompletion.MarkSuccessfulEasyPayPayment(payment);
            }

            await this.DbContext.SaveChangesAsync();
            return donationId;
        }

        private IQueryable<Donation> GetUserDonationHistoryBaseQuery(string userId)
        {
            IQueryable<int> subscriptionDonationIds = this.DbContext.SubscriptionDonations
                .AsNoTracking()
                .Where(sd => sd.DonationId.HasValue)
                .Select(sd => sd.DonationId.Value);

            return this.DbContext.Donations
                .AsNoTracking()
                .Where(p => p.User.Id == userId)
                .Where(p => p.PaymentStatus != PaymentStatus.WaitingPayment
                    || !subscriptionDonationIds.Contains(p.Id));
        }

        private int? GetConfirmedPaymentId(Donation donation)
        {
            return this.DbContext.Entry(donation)
                .Property<int?>("ConfirmedPaymentId")
                .CurrentValue;
        }

        private bool IsConfirmedPayment(
            Donation donation,
            BasePayment payment,
            int? confirmedPaymentId)
        {
            return ReferenceEquals(donation.ConfirmedPayment, payment)
                || (confirmedPaymentId.HasValue && payment.Id > 0 && confirmedPaymentId.Value == payment.Id)
                || (donation.ConfirmedPayment?.Id > 0
                    && payment.Id > 0
                    && donation.ConfirmedPayment.Id == payment.Id);
        }

        private IQueryable<Donation> GetUserDonationHistoryQuery(string userId)
        {
            return this.GetUserDonationHistoryBaseQuery(userId)
                .Include(p => p.FoodBank)
                .Include(p => p.PaymentList)
                .AsSplitQuery()
                .OrderByDescending(p => p.DonationDate);
        }

        private IQueryable<Donation> ApplyUserDonationHistorySearch(IQueryable<Donation> query, string search)
        {
            if (string.IsNullOrWhiteSpace(search))
            {
                return query;
            }

            string term = search.Trim();
            string termLower = term.ToLowerInvariant();
            bool hasAmount = double.TryParse(term, NumberStyles.Any, CultureInfo.InvariantCulture, out double amount)
                || double.TryParse(term, NumberStyles.Any, CultureInfo.CurrentCulture, out amount);
            bool hasYear = int.TryParse(term, NumberStyles.Integer, CultureInfo.InvariantCulture, out int year)
                && term.Length == 4;

            return query.Where(p =>
                (p.FoodBank != null && p.FoodBank.Name.ToLower().Contains(termLower))
                || p.PaymentStatus.ToString().ToLower().Contains(termLower)
                || (p.Nif != null && p.Nif.Contains(term))
                || p.PublicId.ToString().ToLower().Contains(termLower)
                || (hasAmount && Math.Abs(p.DonationAmount - amount) < 0.01)
                || (hasYear && p.DonationDate.Year == year)
                || (termLower.Contains("paypal") && p.PaymentList.OfType<PayPalPayment>().Any())
                || ((termLower.Contains("cart") || termLower.Contains("cred") || termLower.Contains("card") || termLower.Contains("crédito") || termLower.Contains("credito"))
                    && p.PaymentList.OfType<CreditCardPayment>().Any())
                || (termLower.Contains("mbway") && p.PaymentList.OfType<MBWayPayment>().Any())
                || ((termLower.Contains("multi") || termLower.Contains("banco"))
                    && p.PaymentList.OfType<MultiBankPayment>().Any()));
        }

        private IQueryable<Donation> ApplyUserDonationHistorySort(
            IQueryable<Donation> query,
            int sortColumn,
            string sortDirection)
        {
            bool descending = !string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase);

            return sortColumn switch
            {
                2 => descending
                    ? query.OrderByDescending(p => p.FoodBank.Name)
                    : query.OrderBy(p => p.FoodBank.Name),
                3 => descending
                    ? query.OrderByDescending(p => p.DonationAmount)
                    : query.OrderBy(p => p.DonationAmount),
                5 => descending
                    ? query.OrderByDescending(p => p.PaymentStatus)
                    : query.OrderBy(p => p.PaymentStatus),
                _ => descending
                    ? query.OrderByDescending(p => p.DonationDate)
                    : query.OrderBy(p => p.DonationDate),
            };
        }
    }
}
