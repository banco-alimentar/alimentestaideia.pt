// -----------------------------------------------------------------------
// <copyright file="Payment.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.ComponentModel.DataAnnotations;
    using System.Globalization;
    using System.Linq;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Repository;
    using BancoAlimentar.AlimentaEstaIdeia.Repository.AzureTables;
    using BancoAlimentar.AlimentaEstaIdeia.Sas.Core;
    using BancoAlimentar.AlimentaEstaIdeia.Sas.Core.Services;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Telemetry;
    using Easypay.Rest.Client.Api;
    using Easypay.Rest.Client.Client;
    using Easypay.Rest.Client.Model;
    using Microsoft.ApplicationInsights;
    using Microsoft.ApplicationInsights.DataContracts;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.Extensions.Configuration;
    using Newtonsoft.Json;
    using Newtonsoft.Json.Linq;
    using PayPalCheckoutSdk.Orders;
    using Money = PayPalCheckoutSdk.Orders.Money;
    using Single = Easypay.Rest.Client.Model.Single;

    /// <summary>
    /// Payments model.
    /// </summary>
    public class PaymentModel : PageModel
    {
        private const string PayPalAccountRestrictedStatus = "paypal-account-restricted";
        private const string PayPalAccountRestrictedErrorCode = "PAYEE_ACCOUNT_RESTRICTED";
        private readonly IConfiguration configuration;
        private readonly IUnitOfWork context;
        private readonly TelemetryClient telemetryClient;
        private readonly EasyPayBuilder easyPayBuilder;
        private readonly PayPalBuilder paypalBuilder;
        private readonly AdminNotificationService adminNotificationService;

        /// <summary>
        /// Initializes a new instance of the <see cref="PaymentModel"/> class.
        /// </summary>
        /// <param name="configuration">Configuration.</param>
        /// <param name="context">Unit of work.</param>
        /// <param name="easyPayBuilder">Easypay API builder.</param>
        /// <param name="paypalBuilder">PayPal API builder.</param>
        /// <param name="telemetryClient">Telemetry client.</param>
        /// <param name="adminNotificationService">Admin notification service.</param>
        public PaymentModel(
            IConfiguration configuration,
            IUnitOfWork context,
            EasyPayBuilder easyPayBuilder,
            PayPalBuilder paypalBuilder,
            TelemetryClient telemetryClient,
            AdminNotificationService adminNotificationService)
        {
            this.configuration = configuration;
            this.context = context;
            this.telemetryClient = telemetryClient;
            this.easyPayBuilder = easyPayBuilder;
            this.paypalBuilder = paypalBuilder;
            this.adminNotificationService = adminNotificationService;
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
        /// Gets or sets the phone number.
        /// </summary>
        [BindProperty]
        [Phone]
        [Required]
        public string PhoneNumber { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the current error in the payment system.
        /// </summary>
        [BindProperty]
        public bool PaymentStatusError { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the PayPal merchant account is restricted.
        /// </summary>
        [BindProperty]
        public bool PayPalAccountRestricted { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether this is a multibanco payment.
        /// </summary>
        [BindProperty]
        public MultiBankPayment MultiBankPayment { get; set; }

        /// <summary>
        /// Gets or sets the MBWay error.
        /// </summary>
        [BindProperty]
        public string MBWayError { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the MB WAY phone number is invalid.
        /// </summary>
        public bool MBWayPhoneInvalid { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether show PayPal or not.
        /// </summary>
        [BindProperty]
        public bool ShowPayPal { get; set; }

        /// <summary>
        /// Execute the get operation.
        /// </summary>
        /// <param name="publicId">Public donation id.</param>
        /// <param name="paymentStatus">Payment status parameter.</param>
        /// <param name="paymentMbwayError">Paymnet status error.</param>
        /// <returns>Page.</returns>
        public IActionResult OnGet(Guid publicId, string paymentStatus = null, string paymentMbwayError = null)
        {
            string? completedDonationId = HttpContext.Session.GetString(KeyNames.DonationCompletedKey);
            if (!string.IsNullOrEmpty(completedDonationId))
            {
                HttpContext.Session.Remove(KeyNames.DonationCompletedKey);
                return RedirectToPage("/Donation");
            }

            int donationId = 0;

            ShowPayPal = this.HttpContext.GetTenant().IsPayPalEnabled;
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

            if (!string.IsNullOrEmpty(paymentStatus) && paymentStatus == "err")
            {
                PaymentStatusError = true;
            }

            if (string.Equals(paymentStatus, PayPalAccountRestrictedStatus, StringComparison.OrdinalIgnoreCase))
            {
                PayPalAccountRestricted = true;
            }

            if (!string.IsNullOrEmpty(paymentMbwayError))
            {
                MBWayError = paymentMbwayError;
            }

            Donation = this.context.Donation.GetFullDonationById(donationId);
            if (Donation != null && Donation.User != null)
            {
                PhoneNumber = NormalizePortuguesePhoneNumber(Donation.User.PhoneNumber);
            }

            MultiBankPayment = this.context.Donation.GetCurrentMultiBankPayment(donationId);
            if (MultiBankPayment != null && MultiBankPayment.Status == "Success")
            {
                MultiBankPayment = null;
            }

            if (Donation != null && Donation.PaymentStatus == PaymentStatus.Payed)
            {
                return RedirectToPage("./Thanks", new { PublicId = Donation.PublicId });
            }
            else
            {
                if (Donation == null)
                {
                    this.telemetryClient.TrackEvent("DonationIsNull", new Dictionary<string, string>()
                    {
                        { "OriginalDonationId", donationId.ToString() },
                        { "PublicDonationId", publicId.ToString() },
                    });

                    return RedirectToPage("./Donation");
                }
                else
                {
                    return Page();
                }
            }
        }

        /// <summary>
        /// Execute the payment in MBWay.
        /// </summary>
        /// <returns>A <see cref="Task{TResult}"/> representing the result of the asynchronous operation.</returns>
        public async Task<IActionResult> OnPostMbWayAsync()
        {
            Donation = this.context.Donation.GetFullDonationById(DonationId);
            if (Donation?.PaymentStatus == PaymentStatus.Payed)
            {
                return this.RedirectToPage("./Thanks", new { Donation.PublicId });
            }

            PhoneNumber = NormalizePortuguesePhoneNumber(PhoneNumber);
            if (!IsValidPortugueseMobileNumber(PhoneNumber))
            {
                ShowPayPal = this.HttpContext.GetTenant().IsPayPalEnabled;
                Donation = this.context.Donation.GetFullDonationById(DonationId);
                if (Donation == null)
                {
                    return RedirectToPage("./Donation");
                }

                MultiBankPayment = this.context.Donation.GetCurrentMultiBankPayment(DonationId);
                if (MultiBankPayment != null && MultiBankPayment.Status == "Success")
                {
                    MultiBankPayment = null;
                }

                MBWayPhoneInvalid = true;
                return Page();
            }

            string transactionKey = Guid.NewGuid().ToString();
            InlineObject5 targetPayment = await CreateEasyPayPaymentAsync(transactionKey, SinglePaymentMethods.Mbw);

            if (targetPayment != null)
            {
                if (targetPayment.Status == ResponseStatus.Error)
                {
                    return this.RedirectToPage("./Payment", new { Donation.PublicId, paymentStatus = "err" });
                }
                else
                {
#pragma warning disable CS0612 // Type or member is obsolete
                    this.context.Donation.CreateMBWayPayment(
                        Donation,
                        targetPayment.Id.ToString(),
                        transactionKey,
                        targetPayment.Method?.Alias);
#pragma warning restore CS0612 // Type or member is obsolete
                }

                if (!Guid.TryParse(targetPayment.Id, out Guid easyPayPaymentId))
                {
                    MBWayError = "An error ocurred when trying to process the payment method.";
                    return RedirectToPage("./Payment", new { Donation.PublicId, paymentMbwayError = MBWayError });
                }

                return this.RedirectToPage("./Payments/MBWayPayment", new { Donation.PublicId, paymentId = easyPayPaymentId });
            }

            return RedirectToPage("./Payment", new { Donation.PublicId, paymentMbwayError = MBWayError });
        }

        /// <summary>
        /// Execute the payment using credit card.
        /// </summary>
        /// <returns>A <see cref="Task{TResult}"/> representing the result of the asynchronous operation.</returns>
        public async Task<IActionResult> OnPostCreditCardAsync()
        {
            Donation = this.context.Donation.GetFullDonationById(DonationId);
            if (Donation?.PaymentStatus == PaymentStatus.Payed)
            {
                return this.RedirectToPage("./Thanks", new { Donation.PublicId });
            }

            string transactionKey = Guid.NewGuid().ToString();
            InlineObject5 targetPayment = await CreateEasyPayPaymentAsync(transactionKey, SinglePaymentMethods.Cc);
            if (targetPayment != null && targetPayment.Method != null && !string.IsNullOrEmpty(targetPayment.Method.Url))
            {
                string url = targetPayment.Method.Url;
                this.context.Donation.CreateCreditCardPaymnet(
                    Donation,
                    targetPayment.Id.ToString(),
                    transactionKey,
                    url,
                    DateTime.UtcNow);

                return this.Redirect(url);
            }
            else
            {
                MBWayError = "An error ocurred when trying to process the payment method.";
                return RedirectToPage("./Payment", new { Donation.PublicId, paymentMbwayError = MBWayError });
            }
        }

        /// <summary>
        /// Execute the payment using multibanco.
        /// </summary>
        /// <returns>A <see cref="Task{TResult}"/> representing the result of the asynchronous operation.</returns>
        public async Task<IActionResult> OnPostPayWithMultibancoAsync()
        {
            Donation = this.context.Donation.GetFullDonationById(DonationId);
            if (Donation?.PaymentStatus == PaymentStatus.Payed)
            {
                return this.RedirectToPage("./Thanks", new { Donation.PublicId });
            }

            string transactionKey = Guid.NewGuid().ToString();
            InlineObject5 targetPayment = await CreateEasyPayPaymentAsync(transactionKey, SinglePaymentMethods.Mb);
            if (Donation == null)
            {
                EventTelemetry donationNotFound = new EventTelemetry($"Donation-Multibanco-NotFound");
                donationNotFound.Properties.Add($"TransactionKey", transactionKey);
                donationNotFound.Properties.Add("targetPayment.id", targetPayment.Id.ToString());
                this.telemetryClient.TrackEvent(donationNotFound);
            }

            if (targetPayment == null)
            {
                EventTelemetry paymentNotFound = new EventTelemetry($"Payment-Multibanco-NotFound");
                paymentNotFound.Properties.Add($"TransactionKey", transactionKey);
                paymentNotFound.Properties.Add("Donation.Id", Donation?.Id.ToString());
                this.telemetryClient.TrackEvent(paymentNotFound);
                MBWayError = "An error ocurred when trying to process the payment method.";
                return RedirectToPage("./Payment", new { Donation.PublicId, paymentMbwayError = MBWayError });
            }
            else
            {
                this.context.Donation.UpdateMultiBankPayment(
                    Donation,
                    targetPayment.Id.ToString(),
                    transactionKey,
                    targetPayment.Method.Entity.ToString(),
                    targetPayment.Method.Reference);

                return this.RedirectToPage("./Payments/Multibanco", new { Donation.PublicId });
            }
        }

        /// <summary>
        /// This is the starting operation for paying with PayPal. Here we're setuping the PayPal api to redirect the user to the payment web site.
        /// </summary>
        /// <returns>A reference to <see cref="IActionResult"/>.</returns>
        public async Task<IActionResult> OnPostPaypalAsync()
        {
            var currency = "EUR";
            Donation = this.context.Donation.GetFullDonationById(DonationId);

            IActionResult result = null;

            if (Donation != null)
            {
                // Construct a request object and set desired parameters
                // Here, OrdersCreateRequest() creates a POST request to /v2/checkout/orders
                var order = new OrderRequest()
                {
                    CheckoutPaymentIntent = "CAPTURE",
                    PurchaseUnits = new List<PurchaseUnitRequest>()
                    {
                    new PurchaseUnitRequest()
                        {
                        AmountWithBreakdown = new AmountWithBreakdown()
                            {
                                CurrencyCode = currency,
                                Value = Convert.ToString(Donation.DonationAmount, new CultureInfo("en-US")),
                                AmountBreakdown = new AmountBreakdown
                                {
                                    ItemTotal = new Money
                                    {
                                        CurrencyCode = currency,
                                        Value = Convert.ToString(Donation.DonationAmount, new CultureInfo("en-US")),
                                    },
                                    Shipping = new Money
                                    {
                                        CurrencyCode = currency,
                                        Value = "0.00",
                                    },
                                    TaxTotal = new Money
                                    {
                                        CurrencyCode = currency,
                                        Value = "0.00",
                                    },
                                },
                            },
                        Items = new List<PayPalCheckoutSdk.Orders.Item>
                            {
                                new PayPalCheckoutSdk.Orders.Item
                                {
                                Name = "Donativo Banco Alimentar",
                                UnitAmount = new Money
                                    {
                                        CurrencyCode = currency,
                                        Value = Convert.ToString(Donation.DonationAmount, new CultureInfo("en-US")),
                                    },
                                Quantity = "1",
                                Sku = Donation.ServiceReference,
                                },
                            },
                        },
                    },

                    ApplicationContext = new ApplicationContext()
                    {
                        ReturnUrl = string.Format("{0}://{1}{2}", this.Request.Scheme, this.Request.Host.Value, "/Payment?handler=ReferencePayedViaPayPal&donationId=" + Donation.Id),
                        CancelUrl = string.Format("{0}://{1}{2}", this.Request.Scheme, this.Request.Host.Value, "/Payment?donationId=" + Donation.Id),
                    },
                };

                // Call API with your client and get a response for your call
                var request = new OrdersCreateRequest();
                request.Prefer("return=representation");
                request.RequestBody(order);

                PayPalHttp.HttpResponse response;
                try
                {
                    response = await this.paypalBuilder.GetPayPalHttpClient().Execute(request);
                }
                catch (PayPalHttp.HttpException ex) when (IsPayPalAccountRestricted(ex))
                {
                    this.TrackPayPalAccountRestriction(ex);
                    return this.RedirectToPage(
                        "./Payment",
                        new { Donation.PublicId, paymentStatus = PayPalAccountRestrictedStatus });
                }

                var statusCode = response.StatusCode;
                var createdPayment = response.Result<Order>();

                var link = createdPayment.Links
                        .Where(p => p.Rel.ToLowerInvariant() == "approve")
                        .FirstOrDefault();

                if (link != null)
                {
                    result = Redirect(link.Href);
                }
            }
            else
            {
                result = this.RedirectToPage("./Index");
            }

            return result;
        }

        /// <summary>
        /// This is end process for the PayPal payment. When the user successfully pay using PayPal.
        /// </summary>
        /// <param name="donationId">This is our Id for the <see cref="Donation"/>.</param>
        /// <param name="paymentId">PayPal payment id.</param>
        /// <param name="token">PayPal Token.</param>
        /// <param name="payerId">PayPal payer id.</param>
        /// <returns>A reference to <see cref="IActionResult"/>.</returns>
        public async Task<IActionResult> OnGetReferencePayedViaPayPalAsync(int donationId, string paymentId, string token, string payerId)
        {
            Donation = this.context.Donation.GetFullDonationById(donationId);

            var request = new OrdersCaptureRequest(token);
            request.Prefer("return=representation");
            request.RequestBody(new OrderActionRequest());
            var response = await this.paypalBuilder.GetPayPalHttpClient().Execute(request);

            var result = response.Result<Order>();

            if (result.Status == "COMPLETED")
            {
                if (!this.context.Donation.UpdateDonationPaymentId(Donation, result.Status, token, payerId))
                {
                    return RedirectToPage("./Payment", new { PublicId = Donation.PublicId, paymentStatus = "err" });
                }

                await this.adminNotificationService.NotifyDuplicatePaymentIfNeededAsync(Donation.Id);

                return RedirectToPage("./Thanks", new { Donation.PublicId });
            }

            return RedirectToAction("./Payment", new { Donation.PublicId, paymentStatus = result.Status });
        }

        private static string NormalizePortuguesePhoneNumber(string? phoneNumber)
        {
            string normalized = new string((phoneNumber ?? string.Empty)
                .Trim()
                .Where(character => !char.IsWhiteSpace(character) && character != '-' && character != '(' && character != ')' && character != '.')
                .ToArray());

            if (normalized.StartsWith("+351", StringComparison.Ordinal))
            {
                normalized = normalized.Substring("+351".Length);
            }
            else if (normalized.StartsWith("00351", StringComparison.Ordinal))
            {
                normalized = normalized.Substring("00351".Length);
            }

            return normalized;
        }

        private static bool IsValidPortugueseMobileNumber(string phoneNumber)
        {
            return phoneNumber.Length == 9
                && phoneNumber[0] == '9'
                && phoneNumber.All(char.IsAsciiDigit);
        }

        private static bool IsPayPalAccountRestricted(PayPalHttp.HttpException exception)
        {
            return exception != null
                && exception.Message?.IndexOf(PayPalAccountRestrictedErrorCode, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void TrackPayPalAccountRestriction(PayPalHttp.HttpException exception)
        {
            ExceptionTelemetry telemetry = new ExceptionTelemetry(exception)
            {
                SeverityLevel = SeverityLevel.Critical,
            };
            telemetry.Properties["PaymentProvider"] = "PayPal";
            telemetry.Properties["PayPalErrorCode"] = PayPalAccountRestrictedErrorCode;
            telemetry.Properties["PaymentOperation"] = nameof(OnPostPaypalAsync);
            if (this.Donation != null)
            {
                telemetry.Properties["DonationId"] = this.Donation.Id.ToString(CultureInfo.InvariantCulture);
                telemetry.Properties["DonationPublicId"] = this.Donation.PublicId.ToString();
            }

            Sas.Model.Tenant tenant = this.HttpContext.GetTenant();
            if (tenant != null)
            {
                telemetry.Properties["TenantId"] = tenant.Id.ToString(CultureInfo.InvariantCulture);
                telemetry.Properties["TenantName"] = tenant.Name ?? string.Empty;
            }

            this.telemetryClient.TrackException(telemetry);
        }

        private string GetEasyPayId()
        {
            string result = string.Empty;

            if (this.Donation.ConfirmedPayment is EasyPayBaseClass)
            {
                result = ((EasyPayBaseClass)this.Donation.ConfirmedPayment).EasyPayPaymentId;
            }

            return result;
        }

        private async Task<Single?> GetExistingEasyPayPayment(SinglePaymentMethods method)
        {
            Single? result = null;
            if (method == SinglePaymentMethods.Mb || method == SinglePaymentMethods.Mbw)
            {
                ISinglePaymentApi clientApi = this.easyPayBuilder.GetSinglePaymentApi();
                InlineObject8 response = await clientApi.SingleGetAsync(key: Donation.PublicId.ToString());
                if (response != null && response.Data.Count > 0)
                {
                    string easyPayId = GetEasyPayId();
                    result = response.Data.Where(p => p.Id == easyPayId).FirstOrDefault();
                    if (result != null)
                    {
                        this.telemetryClient.TrackEvent("ExistingSinglePayment", new Dictionary<string, string>()
                        {
                            { "PublicId", Donation.PublicId.ToString() },
                            { "PaymentId", result.Id },
                            { "PaymentStatus", result.PaymentStatus.ToString() },
                        });

                        if (!(result.PaymentStatus == SinglePaymentStatus.Paid || result.PaymentStatus == SinglePaymentStatus.Authorised))
                        {
                            try
                            {
                                ApiResponse<object> responseApi = await clientApi.SingleDeleteWithHttpInfoAsync(Guid.Parse(result.Id));
                                if (responseApi.StatusCode == System.Net.HttpStatusCode.NoContent)
                                {
                                    this.context.Donation.DeletePayment(result.Id);
                                }
                            }
                            catch (Exception ex)
                            {
                                this.telemetryClient.TrackException(
                                    ex,
                                    new Dictionary<string, string>()
                                    {
                                        { "PublicId", Donation.PublicId.ToString() },
                                        { "PaymentId", result.Id },
                                        { "PaymentStatus", result.PaymentStatus.ToString() },
                                        { "PaymentOperation", "GetExistingEasyPayPayment-SingleDeleteWithHttpInfoAsync" },
                                    });
                            }

                            result = null;
                        }
                    }
                    else
                    {
                        int count = 0;
                        foreach (Single single in response.Data)
                        {
                            this.telemetryClient.TrackEvent("ExistingSinglePayment-NotFound", new Dictionary<string, string>()
                            {
                                { "PublicId", Donation.PublicId.ToString() },
                                { "PaymentId", single.Id },
                                { "PaymentStatus", single.PaymentStatus.ToString() },
                                { "Count-Index", $"Total: {response.Data.Count} / Index {count}" },
                            });
                            count++;
                        }
                    }
                }
            }

            return result;
        }

        private async Task<InlineObject5> CreateEasyPayPaymentAsync(string transactionKey, SinglePaymentMethods method)
        {
            Sas.Model.Tenant tenant = this.HttpContext.GetTenant();
            Donation = this.context.Donation.GetFullDonationById(DonationId);
            if (Donation?.PaymentStatus == PaymentStatus.Payed)
            {
                return null;
            }

            SinglePaymentAuditingTable auditingTable = new SinglePaymentAuditingTable(
                this.configuration,
                this.Donation.PublicId.ToString(),
                this.Donation.User.Id);

            auditingTable.AddProperty("TransactionKey", transactionKey);
            auditingTable.AddProperty("PaymentMethod", method.ToString());
            auditingTable.AddProperty("DonationId", Donation.Id);
            auditingTable.AddProperty("UserId", Donation.User.Id);
            auditingTable.AddProperty("Amount", Donation.DonationAmount);
            auditingTable.AddProperty("TenantName", tenant.Name);
            auditingTable.AddProperty("TenantId", tenant.Id);

            if (Donation.User.PhoneNumber != PhoneNumber)
            {
                Donation.User.PhoneNumber = PhoneNumber;
                this.context.Complete();
            }

            Single? existing = await this.GetExistingEasyPayPayment(method);
            ApiResponse<InlineObject5> response = null;

            if (existing == null)
            {
                // there are no existing payments for this public donation id.
                SinglePostRequest request = new SinglePostRequest()
                {
                    Key = Donation.PublicId.ToString(),
                    Type = OperationType.Sale,
                    Currency = Currency.EUR,
                    Customer = new Customer()
                    {
                        Email = Donation.User.Email,
                        Name = Donation.User.UserName,
                        Phone = Donation.User.PhoneNumber,
                        PhoneIndicative = "+351",
                        FiscalNumber = Donation.User.Nif,
                        Language = Thread.CurrentThread.CurrentUICulture.TwoLetterISOLanguageName,
                        Key = Donation.User.Id,
                    },
                    Value = (float)Donation.DonationAmount,
                    Method = method,
                    Capture = new CreateCapture(transactionKey: transactionKey, descriptive: $"{tenant.Name} Donation"),
                };
                try
                {
                    response = await this.easyPayBuilder.GetSinglePaymentApi().SinglePostWithHttpInfoAsync(request);
                    if (response?.StatusCode == System.Net.HttpStatusCode.Created && response.Data != null)
                    {
                        auditingTable.AddProperty("EasyPayId", response.Data.Id);
                    }
                    else
                    {
                        auditingTable.AddProperty("Exception", response?.RawContent ?? "EasyPay returned an empty response.");
                        MBWayError = response?.ErrorText ?? "An error occurred while trying to process the payment.";
                    }
                }
                catch (ApiException ex)
                {
                    MBWayError = "An error occurred while trying to process the payment.";
                    this.telemetryClient.TrackException(ex, new Dictionary<string, string>()
                    {
                        { "PublicId", request.Key },
                    });
                    try
                    {
                        auditingTable.AddProperty("Exception", ex.ToString());
                        if (ex.ErrorContent is string)
                        {
                            string json = (string)ex.ErrorContent;
                            JObject obj = JObject.Parse(json);
                            JArray errorList = (JArray)obj["message"];
                            StringBuilder stringBuilder = new StringBuilder();
                            foreach (var item in errorList.Children())
                            {
                                stringBuilder.Append(item.Value<string>());
                                stringBuilder.Append(Environment.NewLine);
                            }

                            MBWayError = stringBuilder.ToString();
                        }
                    }
                    catch (Exception excAuditing)
                    {
                        this.telemetryClient.TrackException(excAuditing);
                    }
                }

                this.telemetryClient.TrackEvent("CreateSinglePayment", auditingTable.GetProperties());
                try
                {
                    auditingTable.SaveEntity();
                }
                catch (Exception ex)
                {
                    // Audit persistence must not replace the payment result after calling the provider.
                    this.telemetryClient.TrackException(ex, new Dictionary<string, string>()
                    {
                        { "PaymentOperation", "SaveSinglePaymentAudit" },
                        { "PaymentMethod", method.ToString() },
                        { "DonationId", Donation.Id.ToString(CultureInfo.InvariantCulture) },
                    });
                }

                return response?.Data;
            }
            else
            {
                return new InlineObject5(
                    ResponseStatus.Ok,
                    new Collection<string>(),
                    existing.Id,
                    existing.Method,
                    new InlineObject5Customer(existing.Customer.Id),
                    null);
            }
        }
    }
}
