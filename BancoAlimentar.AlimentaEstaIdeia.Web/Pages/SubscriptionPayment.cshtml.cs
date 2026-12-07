// -----------------------------------------------------------------------
// <copyright file="SubscriptionPayment.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Security.Claims;
    using System.Threading;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Common;
    using BancoAlimentar.AlimentaEstaIdeia.Common.EasyPay;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Model.Identity;
    using BancoAlimentar.AlimentaEstaIdeia.Repository;
    using BancoAlimentar.AlimentaEstaIdeia.Sas.Core.Services;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Features;
    using Easypay.Rest.Client.Client;
    using Easypay.Rest.Client.Model;
    using Microsoft.ApplicationInsights;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Identity;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Localization;
    using Microsoft.Extensions.Logging;
    using Microsoft.FeatureManagement.Mvc;
    using Newtonsoft.Json;
    using static Easypay.Rest.Client.Model.SubscriptionPostRequest;

    /// <summary>
    /// Subscription payment model class.
    /// </summary>
    [FeatureGate(DevelopingFeatureFlags.SubscriptionPayements)]
    public class SubscriptionPaymentModel : PageModel
    {
        private const double MinimumSubscriptionDonationAmount = 0.50;
        private readonly IConfiguration configuration;
        private readonly IUnitOfWork context;
        private readonly UserManager<WebUser> userManager;
        private readonly EasyPayBuilder easyPayBuilder;
        private readonly IHostEnvironment hostEnvironment;
        private readonly TelemetryClient telemetryClient;
        private readonly ILogger<SubscriptionPaymentModel> logger;
        private readonly IStringLocalizer localizer;

        /// <summary>
        /// Initializes a new instance of the <see cref="SubscriptionPaymentModel"/> class.
        /// </summary>
        /// <param name="configuration">Configuration.</param>
        /// <param name="context">A reference to the <see cref="IUnitOfWork"/>.</param>
        /// <param name="userManager">User manager.</param>
        /// <param name="easyPayBuilder">A referece to the EasyPay builder.</param>
        /// <param name="hostEnvironment">Host environment.</param>
        /// <param name="telemetryClient">Telemetry Client.</param>
        /// <param name="logger">Logger.</param>
        /// <param name="stringLocalizerFactory">Localizer factory.</param>
        public SubscriptionPaymentModel(
            IConfiguration configuration,
            IUnitOfWork context,
            UserManager<WebUser> userManager,
            EasyPayBuilder easyPayBuilder,
            IHostEnvironment hostEnvironment,
            TelemetryClient telemetryClient,
            ILogger<SubscriptionPaymentModel> logger,
            IStringLocalizerFactory stringLocalizerFactory)
        {
            this.configuration = configuration;
            this.context = context;
            this.userManager = userManager;
            this.easyPayBuilder = easyPayBuilder;
            this.hostEnvironment = hostEnvironment;
            this.telemetryClient = telemetryClient;
            this.logger = logger;
            this.localizer = stringLocalizerFactory.Create("Pages.SubscriptionPayment", typeof(SubscriptionPaymentModel).Assembly.GetName().Name);
        }

        /// <summary>
        /// Gets or sets the current donation.
        /// </summary>
        public Donation Donation { get; set; }

        /// <summary>
        /// Gets or sets the donation id.
        /// </summary>
        [BindProperty]
        public int DonationId { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the current error in the payment system.
        /// </summary>
        [BindProperty]
        public bool PaymentStatusError { get; set; }

        /// <summary>
        /// Gets or sets the Frequency for the subscription payment.
        /// </summary>
        [BindProperty]
        public string FrequencyStringValue { get; set; }

        /// <summary>
        /// Gets or sets the subscription frequency.
        /// </summary>
        public FrequencyEnum Frequency { get; set; }

        /// <summary>
        /// Execute the get operation.
        /// </summary>
        /// <param name="publicId">Public donation id.</param>
        /// <param name="frequency">Frequency.</param>
        /// <returns>Page.</returns>
        public IActionResult OnGet(Guid publicId, string frequency)
        {
            int donationId = 0;
            if (publicId != default(Guid))
            {
                donationId = this.context.Donation.GetDonationIdFromPublicId(publicId);
            }
            else
            {
                int? targetDonationId = HttpContext.Session.GetDonationId();
                if (targetDonationId.HasValue)
                {
                    donationId = targetDonationId.Value;
                }
            }

            FrequencyStringValue = frequency;
            Donation = this.context.Donation.GetFullDonationById(donationId);

            if (Donation == null)
            {
                return RedirectToPage("./Error", new { errorMsg = "Doação não encontrada" });
            }
            else
            {
                return Page();
            }
        }

        /// <summary>
        /// Execetue the credit card post payment operation.
        /// </summary>
        /// <returns>A <see cref="Task{TResult}"/> representing the result of the asynchronous operation.</returns>
        public async Task<IActionResult> OnPostCreditCard()
        {
            var user = await userManager.GetUserAsync(new ClaimsPrincipal(User.Identity));

            AlimentaEstaIdeia.Model.Subscription existingSubscription = this.context.SubscriptionRepository.GetSubscriptionFromDonationId(DonationId);
            if (existingSubscription != null && existingSubscription.Status == SubscriptionStatus.Created)
            {
                // retry the subscription if for the current flow we already have donation id
                // and the status of the subscription is created.
                return this.Redirect(existingSubscription.Url);
            }
            else
            {
                Donation = this.context.Donation.GetFullDonationById(DonationId);

                if (Donation == null)
                {
                    return RedirectToPage("./Error", new { errorMsg = "Doação não encontrada" });
                }

                if (Donation.DonationAmount < MinimumSubscriptionDonationAmount)
                {
                    this.ModelState.AddModelError(
                        string.Empty,
                        this.localizer["SubscriptionMinimumAmount"].Value);
                    this.telemetryClient.TrackEvent("SubscriptionPaymentAmountBelowMinimum", new Dictionary<string, string>()
                    {
                        { "DonationId", DonationId.ToString() },
                        { "Amount", Donation.DonationAmount.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                        { "MinimumAmount", MinimumSubscriptionDonationAmount.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                    });
                    return Page();
                }

                string transactionKey = Guid.NewGuid().ToString();
                var easyPaySubcription = CreateEasyPaySubscriptionPaymentAsync(transactionKey, user);

                if (easyPaySubcription.InlineResponse != null)
                {
                    var subscriptionApi = this.easyPayBuilder.GetSubscriptionPaymentApi();
                    string url = easyPaySubcription.InlineResponse.ResolveCheckoutUrl(subscriptionApi);

                    if (string.IsNullOrWhiteSpace(url))
                    {
                        PaymentStatusError = true;
                        this.logger.LogError(
                            "EasyPay created subscription {SubscriptionId} without a checkout URL for donation {DonationId}.",
                            easyPaySubcription.InlineResponse.Id,
                            DonationId);
                        this.telemetryClient.TrackException(new Exception("SubscriptionCheckoutUrlMissing"), new Dictionary<string, string>()
                        {
                            { "DonationId", DonationId.ToString() },
                            { "SubscriptionId", easyPaySubcription.InlineResponse.Id },
                        });
                        return Page();
                    }

                    this.context.SubscriptionRepository.CreateSubscription(
                        Donation,
                        transactionKey,
                        easyPaySubcription.InlineResponse.Id.ToString(),
                        url,
                        user,
                        easyPaySubcription.Request,
                        Frequency);

                    // SubscriptionPost returns the Easypay subscription ID. The initial
                    // capture has a separate payment ID, which is received in the capture
                    // callback. Do not store the subscription ID as a payment ID.
                    this.context.Donation.CreateCreditCardPaymnet(
                        Donation,
                        easyPayId: null,
                        transactionKey: transactionKey,
                        url: url,
                        creationDateTime: DateTime.UtcNow);
                    return this.Redirect(url);
                }
                else
                {
                    PaymentStatusError = true;
                    this.logger.LogError(
                        "EasyPay subscription request returned no response for donation {DonationId}.",
                        DonationId);
                    this.telemetryClient.TrackException(new Exception("SubscriptionPaymentStatusError"), new Dictionary<string, string>()
                    {
                        { "DonationId", DonationId.ToString() },
                        { "InlineResponse", easyPaySubcription.InlineResponse?.ToString() ?? "null" },
                    });
                    return Page();
                }
            }
        }

        private DateTime ConvertFrequencyToDateTime(FrequencyEnum frequency)
        {
            DateTime result = DateTime.MinValue;
            string value = frequency.ToString().TrimStart('_');
            int count = int.Parse(value.Substring(0, 1));
            string modifier = value.Substring(1, 1);
            switch (modifier)
            {
                case "D":
                    {
                        result = DateTime.Now.GetPortugalDateTime().AddDays(count);
                        break;
                    }

                case "W":
                    {
                        result = DateTime.Now.GetPortugalDateTime().AddDays(7 * count);
                        break;
                    }

                case "M":
                    {
                        result = DateTime.Now.GetPortugalDateTime().AddMonths(count);
                        break;
                    }

                case "Y":
                    {
                        result = DateTime.Now.GetPortugalDateTime().AddYears(count);
                        break;
                    }
            }

            return result;
        }

        private (SubscriptionPost201Response InlineResponse, SubscriptionPostRequest Request)
            CreateEasyPaySubscriptionPaymentAsync(string transactionKey, WebUser user)
        {
            this.telemetryClient.TrackEvent("CreateEasyPaySubscriptionPaymentAsync", new Dictionary<string, string>()
                {
                    { "transactionKey", transactionKey },
                    { "FrequencyStringValue", this.FrequencyStringValue },
                });

            Frequency = Enum.Parse<FrequencyEnum>(string.Concat("_", FrequencyStringValue));
            SubscriptionPostRequest request = new SubscriptionPostRequest(
                 capture: new SubscriptionPostRequestCapture(
                    transactionKey: transactionKey,
                    descriptive: "Alimente esta ideia Donation subscription"),
                 startTime: DateTime.UtcNow.GetEasyPayDateTimeString())
            {
                Key = transactionKey,
                ExpirationTime = DateTime.UtcNow.AddYears(value: 10).GetEasyPayDateTimeString(),
                Currency = Currency.EUR,
                Customer = new SubscriptionPostRequestCustomer()
                {
                    Email = Donation.User.Email,
                    Name = Donation.User.UserName,
                    Phone = Donation.User.PhoneNumber,
                    FiscalNumber = Donation.User.Nif,
                    Language = Thread.CurrentThread.CurrentUICulture.TwoLetterISOLanguageName,
                    Key = Donation.User.Id,
                },
                Value = Donation.DonationAmount,
                Frequency = Frequency,
                StartTime = ConvertFrequencyToDateTime(Frequency).GetEasyPayDateTimeString(),
                CaptureNow = true,
                Method = MethodEnum.Cc,
                Failover = false,
                MaxCaptures = 0,
                Retries = this.hostEnvironment.IsDevelopment() && Frequency == FrequencyEnum._1D ? 0 : 3,
                SddMandate = null,
            };

            string json1 = JsonConvert.SerializeObject(request);

            SubscriptionPost201Response response = null;
            try
            {
                response = this.easyPayBuilder.GetSubscriptionPaymentApi().SubscriptionPost(request);
            }
            catch (ApiException ex)
            {
                this.logger.LogError(
                    ex,
                    "EasyPay subscription request failed for donation {DonationId} with HTTP status {EasyPayStatusCode}.",
                    Donation.Id,
                    ex.ErrorCode);
                this.telemetryClient.TrackException(ex, new Dictionary<string, string>()
                {
                    { "TransactionKey", transactionKey },
                    { "DonationId", Donation.Id.ToString() },
                    { "json", json1 },
                });
            }

            return (response, request);
        }
    }
}
