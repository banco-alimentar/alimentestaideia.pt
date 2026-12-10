// -----------------------------------------------------------------------
// <copyright file="MultiBancoPaymentNotificationFunction.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Function
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Model.Identity;
    using BancoAlimentar.AlimentaEstaIdeia.Repository;
    using BancoAlimentar.AlimentaEstaIdeia.Repository.FunctionExecutionReports;
    using Microsoft.ApplicationInsights;
    using Microsoft.ApplicationInsights.DataContracts;
    using Microsoft.ApplicationInsights.Extensibility;
    using Microsoft.Azure.Functions.Worker;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Logging;

    /// <summary>
    /// Multibanco payment noficiation function.
    /// </summary>
    public class MultiBancoPaymentNotificationFunction : MultiTenantFunction
    {
        private HttpClient client = new HttpClient();

        /// <summary>
        /// Initializes a new instance of the <see cref="MultiBancoPaymentNotificationFunction"/> class.
        /// </summary>
        public MultiBancoPaymentNotificationFunction(TelemetryConfiguration telemetryConfiguration, IServiceProvider serviceProvider)
            : base(telemetryConfiguration, serviceProvider)
        {
            this.ExecuteFunction = new Func<IUnitOfWork, ApplicationDbContext, Task>(this.UpdateSubscriptionsFunction);
            this.ExecuteFunctionWithReport = this.UpdateSubscriptionsFunctionWithReport;
        }

        /// <summary>
        /// Execute the function.
        /// </summary>
        /// <param name="timer">Timer.</param>
        /// <param name="token">Cancellation token.</param>
        [Function("MultiBancoPaymentNotificationFunction")]
        public async Task RunAsync([TimerTrigger("0 59 11 * * *", RunOnStartup = true)] TimerInfo timer, CancellationToken token)
        {
            try
            {
                await this.RunFunctionCore();
            }
            catch (Exception ex)
            {
                this.TelemetryClient.TrackException(
                    ex,
                    new Dictionary<string, string>()
                    {
                        { "FunctionName", "MultiBancoPaymentNotificationFunction" },
                    });
            }
        }

        private async Task UpdateSubscriptionsFunction(IUnitOfWork context, ApplicationDbContext applicationDbContext)
        {
            await this.UpdateSubscriptionsFunctionWithReport(context, applicationDbContext, null).ConfigureAwait(false);
        }

        private async Task UpdateSubscriptionsFunctionWithReport(
            IUnitOfWork context,
            ApplicationDbContext applicationDbContext,
            IFunctionExecutionReportExecution report)
        {
            string key = this.Configuration["ApiCertificateV3"];
            string notificationEndpoint = this.Configuration["WebUrl"];

            List<MultiBankPayment> all = context.PaymentNotificationRepository
                .GetMultiBankPaymentsSinceLast3DaysWithoutEmailNotifications();
            report?.SetCounter("candidates", all.Count);
            int sent = 0;
            int failed = 0;
            int missingUsers = 0;

            foreach (var item in all)
            {
                if (!context.PaymentNotificationRepository.IsMultiBankReminderStillEligible(item.Id))
                {
                    continue;
                }

                WebUser user = applicationDbContext.Payments
                    .Include(p => p.Donation.User)
                    .Where(p => p.Id == item.Id)
                    .Select(p => p.Donation.User)
                    .FirstOrDefault();
                if (user != null)
                {
                    // The payment may have completed after the initial candidate check or while
                    // the donor record was loaded. Recheck immediately before calling the web app.
                    if (!context.PaymentNotificationRepository.IsMultiBankReminderStillEligible(item.Id))
                    {
                        continue;
                    }

                    IOperationHolder<RequestTelemetry> requestTelemetry = this.TelemetryClient.StartOperation<RequestTelemetry>("GET MultibancoNotification");
                    var response = await this.client.GetAsync(string.Format(notificationEndpoint, item.Id, key));
                    requestTelemetry.Telemetry.ResponseCode = response.StatusCode.ToString();
                    requestTelemetry.Telemetry.Success = response.IsSuccessStatusCode;
                    requestTelemetry.Telemetry.Url = response.RequestMessage.RequestUri;
                    this.TelemetryClient.StopOperation(requestTelemetry);
                    if (response.IsSuccessStatusCode)
                    {
                        sent++;
                        report?.RecordActivity(
                            "payment-reminder-sent",
                            FunctionExecutionReportActivitySeverity.Information,
                            "A pending multibanco payment reminder was requested.");
                    }
                    else
                    {
                        failed++;
                        report?.RecordActivity(
                            "payment-reminder-failed",
                            FunctionExecutionReportActivitySeverity.Warning,
                            "The pending multibanco payment reminder endpoint returned an unsuccessful status.",
                            new Dictionary<string, long> { { "statusCode", (long)response.StatusCode } });
                    }
                }
                else
                {
                    missingUsers++;
                }
            }

            report?.SetCounter("remindersSent", sent);
            report?.SetCounter("remindersFailed", failed);
            report?.SetCounter("missingUsers", missingUsers);
            if (failed > 0)
            {
                report?.MarkOutcome(sent > 0 ? FunctionExecutionReportOutcome.Partial : FunctionExecutionReportOutcome.Failed);
            }

            this.TelemetryClient.TrackTrace($"There was {all.Count} elements to be proccesed.");
        }
    }
}
