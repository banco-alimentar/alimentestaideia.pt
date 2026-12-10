// -----------------------------------------------------------------------
// <copyright file="AdminErrorNotificationMiddleware.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Middleware
{
    using System;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using Microsoft.ApplicationInsights;
    using Microsoft.AspNetCore.Http;

    /// <summary>Creates admin notifications for HTTP 500 responses and unhandled errors.</summary>
    public class AdminErrorNotificationMiddleware
    {
        private readonly RequestDelegate next;

        /// <summary>Initializes a new instance of the <see cref="AdminErrorNotificationMiddleware"/> class.</summary>
        /// <param name="next">Next request delegate in the pipeline.</param>
        public AdminErrorNotificationMiddleware(RequestDelegate next)
        {
            this.next = next;
        }

        /// <summary>Processes the request and captures server errors.</summary>
        /// <param name="context">Current HTTP request context.</param>
        /// <param name="telemetryClient">Application telemetry client.</param>
        public async Task InvokeAsync(HttpContext context, TelemetryClient telemetryClient)
        {
            try
            {
                await this.next(context);
            }
            catch (Exception exception)
            {
                await TryCreateNotificationAsync(
                    context,
                    telemetryClient,
                    exception.GetType().Name,
                    "An unhandled exception produced an internal server error.");
                throw;
            }

            if (context.Response.StatusCode == StatusCodes.Status500InternalServerError)
            {
                await TryCreateNotificationAsync(
                    context,
                    telemetryClient,
                    "HTTP 500",
                    "The request returned an internal server error.");
            }
        }

        private static async Task TryCreateNotificationAsync(
            HttpContext context,
            TelemetryClient telemetryClient,
            string errorType,
            string summary)
        {
            try
            {
                var service = context.RequestServices.GetService(typeof(AdminNotificationService)) as AdminNotificationService;
                if (service == null)
                {
                    return;
                }

                string requestId = context.TraceIdentifier;
                string details = $"{summary} Request id: {requestId}. Error type: {errorType}.";
                await service.CreateAsync(
                    AdminNotificationType.InternalServerError,
                    "Internal Server Error",
                    details,
                    $"http-500:{requestId}",
                    requestId: requestId);
            }
            catch (Exception notificationException)
            {
                telemetryClient.TrackException(notificationException);
            }
        }
    }
}
