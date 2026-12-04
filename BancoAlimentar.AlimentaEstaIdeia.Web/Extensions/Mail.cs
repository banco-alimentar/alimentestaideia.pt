// -----------------------------------------------------------------------
// <copyright file="Mail.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Extensions
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Mail;
    using System.Net.Mime;
    using System.Text;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Repository;
    using BancoAlimentar.AlimentaEstaIdeia.Repository.Validation;
    using BancoAlimentar.AlimentaEstaIdeia.Sas.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Pages;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services.Invoices;
    using Microsoft.ApplicationInsights;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Localization;
    using Microsoft.FeatureManagement;

    /// <inheritdoc/>
    public class Mail : IMail
    {
        private readonly IViewRenderService renderService;
        private readonly IWebHostEnvironment webHostEnvironment;
        private readonly IConfiguration configuration;
        private readonly IStringLocalizerFactory stringLocalizerFactory;
        private readonly IFeatureManager featureManager;
        private readonly TelemetryClient telemetryClient;
        private readonly IWebHostEnvironment env;
        private readonly NifApiValidator nifApiValidator;
        private readonly IInvoiceDownloadTokenService invoiceDownloadTokenService;
        private readonly IServiceScopeFactory serviceScopeFactory;
        private readonly IHttpContextAccessor? httpContextAccessor;

        /// <summary>
        /// Initializes a new instance of the <see cref="Mail"/> class.
        /// </summary>
        /// <param name="renderService">Render service.</param>
        /// <param name="webHostEnvironment">Web host environment.</param>
        /// <param name="configuration">Configuration.</param>
        /// <param name="stringLocalizerFactory">Localization factory.</param>
        /// <param name="featureManager">Feature manager.</param>
        /// <param name="telemetryClient">Telemetry client.</param>
        /// <param name="env">Web host environemnt.</param>
        /// <param name="nifApiValidator">Nif API validation.</param>
        /// <param name="invoiceDownloadTokenService">Signed invoice download token service.</param>
        /// <param name="serviceScopeFactory">Service scope factory for isolated email-audit writes.</param>
        /// <param name="httpContextAccessor">Accessor for the current request host.</param>
        public Mail(
            IViewRenderService renderService,
            IWebHostEnvironment webHostEnvironment,
            IConfiguration configuration,
            IStringLocalizerFactory stringLocalizerFactory,
            IFeatureManager featureManager,
            TelemetryClient telemetryClient,
            IWebHostEnvironment env,
            NifApiValidator nifApiValidator,
            IInvoiceDownloadTokenService invoiceDownloadTokenService,
            IServiceScopeFactory serviceScopeFactory,
            IHttpContextAccessor? httpContextAccessor = null)
        {
            this.renderService = renderService;
            this.webHostEnvironment = webHostEnvironment;
            this.configuration = configuration;
            this.stringLocalizerFactory = stringLocalizerFactory;
            this.featureManager = featureManager;
            this.telemetryClient = telemetryClient;
            this.env = env;
            this.nifApiValidator = nifApiValidator;
            this.invoiceDownloadTokenService = invoiceDownloadTokenService;
            this.serviceScopeFactory = serviceScopeFactory;
            this.httpContextAccessor = httpContextAccessor;
        }

        /// <inheritdoc/>
        public string LastSendError { get; private set; }

        /// <inheritdoc/>
        public async Task<bool> GenerateInvoiceAndSendByEmail(
            Donation donation,
            HttpRequest request,
            IUnitOfWork context,
            Tenant tenant)
        {
            List<BasePayment> payments = context.Donation.GetPaymentsForDonation(donation.Id);
            Subscription subscription = context.SubscriptionRepository.GetSubscriptionFromDonationId(donation.Id);

            var paymentIds = string.Join(',', payments.Select(p => p.Id.ToString()));

            if (donation.PaymentStatus != PaymentStatus.Payed)
            {
                this.telemetryClient.TrackEvent("SendInvoiceEmailWantsReceipt", new Dictionary<string, string>()
                    {
                        { "Donation.Id", donation.Id.ToString() },
                        { "PaymentStatus", donation.PaymentStatus.ToString() },
                        { "paymentIds", paymentIds?.ToString() },
                    });
            }

            if (subscription == null)
            {
                if (donation.WantsReceipt.HasValue && donation.WantsReceipt.Value && donation.PaymentStatus == PaymentStatus.Payed)
                {
                    this.telemetryClient.TrackEvent("SendInvoiceEmailWantsReceipt", new Dictionary<string, string>() { { "DonationId", donation.Id.ToString() } });

                    (Invoice invoice, Stream pdfFile, InvoiceStatusResult invoiceStatusResult) = await GenerateInvoice(donation.PublicId.ToString(), context, tenant, this.telemetryClient);

                    return SendConfirmedPaymentMailToDonor(
                        this.configuration,
                        donation,
                        string.Join(',', context.Donation.GetPaymentsForDonation(donation.Id).Select(p => p.Id.ToString())),
                        this.configuration["Email.ConfirmPaymentWithInvoice.Subject"],
                        Path.Combine(
                            this.webHostEnvironment.WebRootPath,
                            this.configuration.GetFilePath("Email.ConfirmPaymentWithInvoice.Body.Path")),
                        context.Donation.GetPaymentHumanName(donation.ConfirmedPayment),
                        null,
                        request,
                        pdfFile,
                        string.Concat(context.Invoice.GetInvoiceName(invoice), ".pdf"));
                }
                else
                {
                    this.telemetryClient.TrackEvent("SendInvoiceEmailNoReceipt", new Dictionary<string, string>() { { "DonationId", donation.Id.ToString() } });
                    return SendConfirmedPaymentMailToDonor(
                        this.configuration,
                        donation,
                        string.Join(',', context.Donation.GetPaymentsForDonation(donation.Id).Select(p => p.Id.ToString())),
                        this.configuration["Email.ConfirmPaymentNoInvoice.Subject"],
                        Path.Combine(
                            this.webHostEnvironment.WebRootPath,
                            this.configuration.GetFilePath("Email.ConfirmPaymentNoInvoice.Body.Path")),
                        context.Donation.GetPaymentHumanName(donation.ConfirmedPayment),
                        null,
                        request);
                }
            }
            else
            {
                // This donation referes to a subscription
                if (donation.WantsReceipt.HasValue && donation.WantsReceipt.Value)
                {
                    this.telemetryClient.TrackEvent("SendSubscriptionEmailWantsReceipt", new Dictionary<string, string>() { { "DonationId", donation.Id.ToString() } });

                    (Invoice invoice, Stream pdfFile, InvoiceStatusResult invoiceStatusResult) = await GenerateInvoice(donation.PublicId.ToString(), context, tenant, this.telemetryClient);

                    return SendConfirmedPaymentMailToDonor(
                        this.configuration,
                        donation,
                        string.Join(',', context.Donation.GetPaymentsForDonation(donation.Id).Select(p => p.Id.ToString())),
                        this.configuration["Email.Subscription.ConfirmPaymentWithInvoice.Subject"],
                        Path.Combine(
                            this.webHostEnvironment.WebRootPath,
                            this.configuration.GetFilePath("Email.Subscription.ConfirmPaymentWithInvoice.Body.Path")),
                        context.Donation.GetPaymentHumanName(donation.ConfirmedPayment),
                        subscription.PublicId.ToString(),
                        request,
                        pdfFile,
                        string.Concat(context.Invoice.GetInvoiceName(invoice), ".pdf"));
                }
                else
                {
                    this.telemetryClient.TrackEvent("SendSubscriptionEmailNoReceipt", new Dictionary<string, string>() { { "DonationId", donation.Id.ToString() } });

                    return SendConfirmedPaymentMailToDonor(
                        this.configuration,
                        donation,
                        string.Join(',', context.Donation.GetPaymentsForDonation(donation.Id).Select(p => p.Id.ToString())),
                        this.configuration["Email.ConfirmPaymentNoInvoice.Subject"],
                        Path.Combine(
                            this.webHostEnvironment.WebRootPath,
                            this.configuration.GetFilePath("Email.ConfirmPaymentNoInvoice.Body.Path")),
                        context.Donation.GetPaymentHumanName(donation.ConfirmedPayment),
                        subscription.PublicId.ToString(),
                        request);
                }
            }
        }

        /// <inheritdoc/>
        public virtual bool SendMail(
            string body,
            string subject,
            string mailTo,
            Stream stream,
            string attachmentName,
            IConfiguration configuration,
            string userId = null,
            int? paymentId = null)
        {
            this.LastSendError = null;

            body = EmailHtmlTemplate.Apply(body, configuration[EmailHtmlTemplate.ConfigurationKey], this.GetEmailBaseUrl(configuration));

            bool localCapture = LocalEmailCapture.IsEnabled(configuration);
            if (!localCapture && !Convert.ToBoolean(configuration["IsEmailEnabled"]))
            {
                this.telemetryClient.TrackEvent("EmailIsNotEanbled");
                return true;
            }

            // The explicit local profile must not inherit or fall back to tenant SMTP settings.
            using var client = LocalEmailCapture.CreateClient(configuration, this.env.EnvironmentName) ?? new SmtpClient
            {
                Host = configuration["Smtp:Host"],
                Port = Convert.ToInt32(configuration["Smtp:Port"]),
            };

            if (!localCapture)
            {
                bool useCredentials = Convert.ToBoolean(configuration["Smtp:UseCredentials"]);
                if (useCredentials)
                {
                    var smtpUserInfo = new NetworkCredential(
                        configuration["Smtp:User"],
                        configuration["Smtp:Password"]);

                    client.UseDefaultCredentials = false;
                    client.Credentials = smtpUserInfo;
                }

                client.EnableSsl = Convert.ToBoolean(configuration["Smtp:EnableSsl"]);
            }

            client.DeliveryMethod = SmtpDeliveryMethod.Network;

            Attachment attachment = null;

            if (stream != null)
            {
                attachment = new Attachment(stream, attachmentName)
                {
                    ContentType = new ContentType("application/pdf; charset=UTF-8"),
                };
            }

            var message = new MailMessage
            {
                From = new MailAddress(configuration["EmailFrom"]),
                Body = body,
                Subject = subject,
                BodyEncoding = Encoding.UTF8,
                SubjectEncoding = Encoding.UTF8,
                IsBodyHtml = true,
            };

            message.To.Add(new MailAddress(mailTo));
            if (attachment != null)
            {
                message.Attachments.Add(attachment);
            }

            bool result = false;
            try
            {
                client.Send(message);
                this.telemetryClient.TrackEvent("EmailSent");
                this.RecordEmailCommunication(message.From.Address, mailTo, message.Subject, userId, paymentId);
                result = true;
            }
            catch (Exception ex)
            {
                this.LastSendError = GetExceptionDetails(ex);
                this.telemetryClient.TrackException(ex);
            }

            return result;
        }

        /// <inheritdoc/>
        public bool SendSubscriptionPaymentFailedEmail(
            Donation donation,
            Guid publicSubscriptionId,
            HttpRequest request,
            int paymentId)
        {
            if (donation?.User == null || request == null)
            {
                throw new ArgumentNullException(donation?.User == null ? nameof(donation) : nameof(request));
            }

            string subject = this.configuration["Email.Subscription.PaymentFailed.Subject"];
            string templatePath = Path.Combine(
                this.webHostEnvironment.WebRootPath,
                this.configuration.GetFilePath("Email.Subscription.PaymentFailed.Body.Path"));
            if (!File.Exists(templatePath))
            {
                this.telemetryClient.TrackException(new FileNotFoundException("File not found", templatePath));
                return false;
            }

            string subscriptionUrl = string.Concat(
                request.Scheme,
                "://",
                request.Host.Value,
                "/Identity/Account/Manage/Subscriptions/Details?publicId=",
                Uri.EscapeDataString(publicSubscriptionId.ToString()));
            string body = File.ReadAllText(templatePath)
                .Replace("{donorName}", WebUtility.HtmlEncode(donation.User.UserName ?? donation.User.Email), StringComparison.Ordinal)
                .Replace("{amount}", WebUtility.HtmlEncode(donation.DonationAmount.ToString("F2", CultureInfo.GetCultureInfo("pt-PT"))), StringComparison.Ordinal)
                .Replace("{subscriptionUrl}", WebUtility.HtmlEncode(subscriptionUrl), StringComparison.Ordinal);

            return this.SendMail(
                body,
                subject,
                donation.User.Email,
                null,
                null,
                this.configuration,
                donation.User.Id,
                paymentId);
        }

        /// <inheritdoc/>
        public bool SendMultibancoReferenceMailToDonor(
            IConfiguration configuration,
            Donation donation,
            string messageBodyPath)
        {
            string subject = configuration["Email.ReferenceToDonor.Subject"];
            string mailTo = donation.User.Email;

            if (File.Exists(messageBodyPath))
            {
                string mailBody = File.ReadAllText(messageBodyPath);
                string body = string.Format(mailBody, donation.ServiceEntity, donation.ServiceReference, donation.DonationAmount.ToString("F2", CultureInfo.GetCultureInfo("pt-PT")));
                return SendMail(body, subject, mailTo, null, null, configuration, donation.User?.Id, null);
            }
            else
            {
                this.telemetryClient.TrackException(new FileNotFoundException("File not found", messageBodyPath));
                return false;
            }
        }

        /// <summary>
        /// Create a new PDF invoice.
        /// </summary>
        /// <param name="publicId">the public Id of the donation.</param>
        /// <param name="context">Context.</param>
        /// <param name="tenant">Current tenant.</param>
        /// <param name="telemetryClient">TelemetryClient.</param>
        /// <returns>(Invoice invoice, Stream pdfFile).</returns>
        protected virtual async Task<(Invoice Invoice, Stream PdfFile, InvoiceStatusResult InvoiceStatusResult)> GenerateInvoice(
            string publicId,
            IUnitOfWork context,
            Tenant tenant,
            TelemetryClient telemetryClient)
        {
            GenerateInvoice pdfInvoiceGenerator = new GenerateInvoice(
                context,
                this.renderService,
                this.webHostEnvironment,
                this.configuration,
                this.stringLocalizerFactory,
                this.featureManager,
                this.env,
                this.nifApiValidator,
                this.telemetryClient);

            return await pdfInvoiceGenerator.GeneratePDFInvoiceAsync(publicId, tenant);
        }

        private static string GetExceptionDetails(Exception exception)
        {
            List<string> details = new List<string>();
            Exception current = exception;
            while (current != null)
            {
                details.Add($"{current.GetType().Name}: {current.Message}");
                current = current.InnerException;
            }

            return string.Join(" | ", details);
        }

        private bool SendConfirmedPaymentMailToDonor(
            IConfiguration configuration,
            Donation donation,
            string paymentIds,
            string subject,
            string messageBodyPath,
            string paymentSystem,
            string publicSubscriptionId,
            HttpRequest request,
            Stream stream = null,
            string attachmentName = null)
        {
            if (publicSubscriptionId != null && donation.WantsReceipt == true)
            {
                subject = subject.AddReferralCampaign(donation);
            }

            string mailTo = donation.User.Email;

            if (File.Exists(messageBodyPath))
            {
                string mailBody = File.ReadAllText(messageBodyPath);
                mailBody = mailBody.Replace("{donationId}", donation.Id.ToString());
                mailBody = mailBody.Replace("{paymentId}", paymentIds);
                mailBody = mailBody.Replace("{PaymentSystem}", paymentSystem);
                if (publicSubscriptionId != null)
                {
                    mailBody = mailBody.Replace("{publicSubscriptionId}", publicSubscriptionId);
                }

                mailBody = mailBody.Replace("{publicDonationId}", donation.PublicId.ToString());
                mailBody = mailBody.Replace("{invoiceDownloadUrl}", this.invoiceDownloadTokenService.BuildDownloadUrl(request, donation.PublicId));
                mailBody = mailBody.Replace("{Scheme}", request.Scheme);
                mailBody = mailBody.Replace("{Host}", request.Host.Value);
                mailBody = mailBody.AddReferralCampaignToBody(donation);
                return SendMail(
                    mailBody,
                    subject,
                    mailTo,
                    stream,
                    attachmentName,
                    configuration,
                    donation.User?.Id,
                    donation.ConfirmedPayment?.Id);
            }
            else
            {
                this.telemetryClient.TrackException(new FileNotFoundException("File not found", messageBodyPath));
                return false;
            }
        }

        private void RecordEmailCommunication(
            string fromAddress,
            string toAddress,
            string subject,
            string userId,
            int? paymentId)
        {
            try
            {
                using IServiceScope scope = this.serviceScopeFactory.CreateScope();
                ApplicationDbContext context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                string resolvedUserId = userId;
                if (string.IsNullOrWhiteSpace(resolvedUserId))
                {
                    resolvedUserId = context.Users
                        .Where(user => user.Email == toAddress)
                        .Select(user => user.Id)
                        .FirstOrDefault();
                }

                context.EmailCommunications.Add(new EmailCommunication
                {
                    FromAddress = fromAddress,
                    ToAddress = toAddress,
                    SentAtUtc = DateTime.UtcNow,
                    Subject = subject,
                    UserId = resolvedUserId,
                    PaymentId = paymentId,
                });
                context.SaveChanges();
            }
            catch (Exception exception)
            {
                this.telemetryClient.TrackException(
                    exception,
                    new Dictionary<string, string>
                    {
                        { "Operation", "RecordEmailCommunication" },
                    });
            }
        }

        private string? GetEmailBaseUrl(IConfiguration emailConfiguration)
        {
            HttpRequest? request = this.httpContextAccessor?.HttpContext?.Request;
            if (request != null
                && request.Host.HasValue
                && (string.Equals(request.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(request.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                return $"{request.Scheme}://{request.Host}{request.PathBase}";
            }

            return emailConfiguration["Email:BaseUrl"];
        }
    }
}
