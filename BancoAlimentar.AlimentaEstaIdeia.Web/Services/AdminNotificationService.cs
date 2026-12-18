// -----------------------------------------------------------------------
// <copyright file="AdminNotificationService.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Services
{
    using System;
    using System.ComponentModel.DataAnnotations;
    using System.Linq;
    using System.Net;
    using System.Reflection;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Extensions;
    using Microsoft.ApplicationInsights;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Http;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Configuration;

    /// <summary>Reads and writes admin notifications and their email preferences.</summary>
    public class AdminNotificationService
    {
        private const string EmailAddressKey = "AdminNotifications.EmailAddress";
        private const string DuplicatePaymentEmailKey = "AdminNotifications.DuplicatePaymentEmailEnabled";
        private const string InternalServerErrorEmailKey = "AdminNotifications.InternalServerErrorEmailEnabled";
        private readonly ApplicationDbContext context;
        private readonly IMail mail;
        private readonly IConfiguration configuration;
        private readonly TelemetryClient telemetryClient;
        private readonly IHttpContextAccessor httpContextAccessor;
        private readonly IWebHostEnvironment webHostEnvironment;

        /// <summary>Initializes a new instance of the <see cref="AdminNotificationService"/> class.</summary>
        /// <param name="context">Tenant application database context.</param>
        /// <param name="mail">Email sender.</param>
        /// <param name="configuration">Application configuration.</param>
        /// <param name="telemetryClient">Application telemetry client.</param>
        /// <param name="httpContextAccessor">Current HTTP request accessor.</param>
        /// <param name="webHostEnvironment">Web host environment.</param>
        public AdminNotificationService(
            ApplicationDbContext context,
            IMail mail,
            IConfiguration configuration,
            TelemetryClient telemetryClient,
            IHttpContextAccessor httpContextAccessor,
            IWebHostEnvironment webHostEnvironment)
        {
            this.context = context;
            this.mail = mail;
            this.configuration = configuration;
            this.telemetryClient = telemetryClient;
            this.httpContextAccessor = httpContextAccessor;
            this.webHostEnvironment = webHostEnvironment;
        }

        /// <summary>Gets the configured admin notification email settings.</summary>
        /// <returns>The current tenant's notification email settings.</returns>
        public async Task<AdminNotificationSettings> GetSettingsAsync()
        {
            var values = await this.context.Configurations.AsNoTracking()
                .Where(item => item.Name == EmailAddressKey
                    || item.Name == DuplicatePaymentEmailKey
                    || item.Name == InternalServerErrorEmailKey)
                .ToDictionaryAsync(item => item.Name, item => item.Value);
            values.TryGetValue(EmailAddressKey, out string emailAddress);
            values.TryGetValue(DuplicatePaymentEmailKey, out string duplicatePaymentEmailEnabled);
            values.TryGetValue(InternalServerErrorEmailKey, out string internalServerErrorEmailEnabled);
            return new AdminNotificationSettings
            {
                EmailAddress = emailAddress ?? string.Empty,
                DuplicatePaymentEmailEnabled = ReadBoolean(duplicatePaymentEmailEnabled ?? string.Empty),
                InternalServerErrorEmailEnabled = ReadBoolean(internalServerErrorEmailEnabled ?? string.Empty),
            };
        }

        /// <summary>Saves tenant-scoped email settings.</summary>
        /// <param name="settings">Settings to save.</param>
        public async Task SaveSettingsAsync(AdminNotificationSettings settings)
        {
            await this.SetConfigurationValueAsync(EmailAddressKey, settings.EmailAddress?.Trim() ?? string.Empty);
            await this.SetConfigurationValueAsync(DuplicatePaymentEmailKey, settings.DuplicatePaymentEmailEnabled.ToString());
            await this.SetConfigurationValueAsync(InternalServerErrorEmailKey, settings.InternalServerErrorEmailEnabled.ToString());
            await this.context.SaveChangesAsync();
        }

        /// <summary>Creates one notification and sends its configured email once.</summary>
        /// <param name="type">Notification type.</param>
        /// <param name="title">Notification title.</param>
        /// <param name="details">Safe diagnostic details.</param>
        /// <param name="idempotencyKey">Unique key for this notification event.</param>
        /// <param name="donationId">Optional related donation identifier.</param>
        /// <param name="paymentId">Optional related payment identifier.</param>
        /// <param name="requestId">Optional request identifier.</param>
        /// <param name="operationId">Optional Application Insights operation identifier.</param>
        /// <returns>True when a new notification was persisted.</returns>
        public async Task<bool> CreateAsync(
            AdminNotificationType type,
            string title,
            string details,
            string idempotencyKey,
            int? donationId = null,
            int? paymentId = null,
            string requestId = null,
            string operationId = null)
        {
            if (string.IsNullOrWhiteSpace(idempotencyKey))
            {
                throw new ArgumentException("An idempotency key is required.", nameof(idempotencyKey));
            }

            string boundedIdempotencyKey = Limit(idempotencyKey, 200);
            if (await this.context.AdminNotifications.AnyAsync(item => item.IdempotencyKey == boundedIdempotencyKey))
            {
                return false;
            }

            var notification = new AdminNotification
            {
                Type = type,
                Title = Limit(title, 200),
                Details = Limit(details, 2000),
                CreatedAtUtc = DateTime.UtcNow,
                DonationId = donationId,
                PaymentId = paymentId,
                RequestId = Limit(requestId, 128),
                IdempotencyKey = boundedIdempotencyKey,
            };
            this.context.AdminNotifications.Add(notification);
            try
            {
                await this.context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                this.context.Entry(notification).State = EntityState.Detached;
                if (await this.context.AdminNotifications.AnyAsync(item => item.IdempotencyKey == boundedIdempotencyKey))
                {
                    return false;
                }

                throw;
            }

            await this.TrySendEmailAsync(notification, operationId);
            return true;
        }

        /// <summary>Returns the number of unread tenant notifications.</summary>
        /// <returns>The number of unread notifications.</returns>
        public Task<int> GetUnreadCountAsync()
        {
            return this.context.AdminNotifications.CountAsync(item => !item.IsRead);
        }

        /// <summary>Creates a notification when a second successful payment is recorded.</summary>
        /// <param name="donationId">Donation to check for duplicate successful payments.</param>
        public async Task NotifyDuplicatePaymentIfNeededAsync(int donationId)
        {
            try
            {
                Donation donation = await this.context.Donations
                    .Include(item => item.ConfirmedPayment)
                    .FirstOrDefaultAsync(item => item.Id == donationId);
                if (donation == null || donation.PaymentStatus != PaymentStatus.Payed)
                {
                    return;
                }

                var payments = await this.context.Payments
                    .Where(payment => EF.Property<int?>(payment, "DonationId") == donationId)
                    .ToListAsync();
                var successfulPayments = payments.Where(payment =>
                    payment.Completed.HasValue
                    && (string.Equals(payment.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(payment.Status, "Success", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(payment.Status, "Paid", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(payment.Status, "Authorised", StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(payment => payment.Completed)
                    .ThenBy(payment => payment.Id)
                    .ToList();
                if (successfulPayments.Count < 2)
                {
                    return;
                }

                int canonicalPaymentId = donation.ConfirmedPayment?.Id ?? successfulPayments[0].Id;
                foreach (BasePayment duplicatePayment in successfulPayments.Where(payment => payment.Id != canonicalPaymentId))
                {
                    await this.CreateAsync(
                        AdminNotificationType.DuplicatePayment,
                        "Duplicate donation payment",
                        $"Donation {donationId} has more than one successful payment. Review the donation and reconcile the provider records.",
                        $"duplicate-payment:{duplicatePayment.Id}",
                        donationId,
                        duplicatePayment.Id);
                }
            }
            catch (Exception exception)
            {
                this.telemetryClient.TrackException(exception);
            }
        }

        private static bool ReadBoolean(string value)
        {
            return bool.TryParse(value, out bool enabled) && enabled;
        }

        private static string Limit(string value, int maximumLength)
        {
            value ??= string.Empty;
            return value.Length <= maximumLength ? value : value.Substring(0, maximumLength);
        }

        private async Task SetConfigurationValueAsync(string name, string value)
        {
            Configuration setting = await this.context.Configurations.FirstOrDefaultAsync(item => item.Name == name);
            if (setting == null)
            {
                this.context.Configurations.Add(new Configuration { Name = name, Value = value, Created = DateTime.UtcNow });
            }
            else
            {
                setting.Value = value;
            }
        }

        private async Task TrySendEmailAsync(AdminNotification notification, string operationId)
        {
            try
            {
                AdminNotificationSettings settings = await this.GetSettingsAsync();
                bool enabled = notification.Type switch
                {
                    AdminNotificationType.DuplicatePayment => settings.DuplicatePaymentEmailEnabled,
                    AdminNotificationType.InternalServerError => settings.InternalServerErrorEmailEnabled,
                    _ => false,
                };
                if (!enabled || string.IsNullOrWhiteSpace(settings.EmailAddress)
                    || !new EmailAddressAttribute().IsValid(settings.EmailAddress))
                {
                    return;
                }

                string body = $"<p>{WebUtility.HtmlEncode(notification.Title)}</p><p>{WebUtility.HtmlEncode(notification.Details)}</p>";
                if (notification.DonationId.HasValue)
                {
                    body += $"<p>Donation id: {notification.DonationId.Value}</p>";
                }

                if (notification.PaymentId.HasValue)
                {
                    body += $"<p>Payment id: {notification.PaymentId.Value}</p>";
                }

                body += this.BuildApplicationInsightsLink(operationId);
                body += this.BuildSolutionContext();

                bool sent = this.mail.SendMail(
                    body,
                    notification.Title,
                    settings.EmailAddress,
                    null,
                    null,
                    this.configuration);
                if (!sent)
                {
                    this.telemetryClient.TrackEvent("AdminNotificationEmailFailed");
                }
            }
            catch (Exception exception)
            {
                this.telemetryClient.TrackException(exception);
            }
        }

        private string BuildApplicationInsightsLink(string operationId)
        {
            if (string.IsNullOrWhiteSpace(operationId))
            {
                return "<p><strong>Application Insights:</strong> Operation ID unavailable; search the Logs table by the UTC timestamp and request details.</p>";
            }

            string query = "union isfuzzy=true withsource=Table exceptions, requests "
                + $"| where operation_Id == \"{operationId}\" "
                + "| order by timestamp asc";
            string encodedQuery = Uri.EscapeDataString(query);
            string logsResourceId = this.configuration["ApplicationInsights:LogsResourceId"];
            string resourcePath = string.IsNullOrWhiteSpace(logsResourceId)
                ? string.Empty
                : $"/resourceId/{Uri.EscapeDataString(logsResourceId)}";
            string logsUrl = "https://portal.azure.com/#blade/Microsoft_Azure_Monitoring_Logs/LogsBlade"
                + resourcePath
                + $"/source/LogsBlade.AnalyticsShareLinkToQuery/q/{encodedQuery}/timespan/P30D";
            return $"<p><a href=\"{WebUtility.HtmlEncode(logsUrl)}\">Investigate this error in Application Insights</a></p>";
        }

        private string BuildSolutionContext()
        {
            HttpRequest request = this.httpContextAccessor.HttpContext?.Request;
            string solutionUrl = request == null ? "Unavailable" : $"{request.Scheme}://{request.Host}";
            string informationalVersion = typeof(AdminNotificationService).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? typeof(AdminNotificationService).Assembly.GetName().Version?.ToString()
                ?? "Unavailable";

            return $"<hr /><p><strong>Environment:</strong> {WebUtility.HtmlEncode(this.webHostEnvironment.EnvironmentName)}</p>"
                + $"<p><strong>Solution URL:</strong> {WebUtility.HtmlEncode(solutionUrl)}</p>"
                + $"<p><strong>Version:</strong> {WebUtility.HtmlEncode(informationalVersion)}</p>";
        }
    }
}
