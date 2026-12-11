// -----------------------------------------------------------------------
// <copyright file="PaymentServiceCollectionExtensions.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Extensions
{
    using System;
    using System.Net;
    using System.Threading.RateLimiting;
    using BancoAlimentar.AlimentaEstaIdeia.Sas.Core.Services;
    using BancoAlimentar.AlimentaEstaIdeia.Web;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Pages;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Pages.Tenants;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services.EasyPay;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services.Invoices;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Diagnostics;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.RateLimiting;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Localization;

    /// <summary>
    /// Registers payment, invoice, and mail services.
    /// </summary>
    public static class PaymentServiceCollectionExtensions
    {
        /// <summary>
        /// Adds services used by payment and invoice flows.
        /// </summary>
        /// <param name="services">The collection that receives payment registrations.</param>
        /// <param name="configuration">The host configuration.</param>
        /// <returns>The configured payment service collection.</returns>
        public static IServiceCollection AddPaymentServices(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddScoped<EasyPayBuilder>();
            services.Configure<EasyPayWebhookVerificationOptions>(
                configuration.GetSection(EasyPayWebhookVerificationOptions.SectionName));
            services.AddScoped<EasyPayApiCredentialsFactory>();
            services.AddSingleton<IEasyPayProviderApiFactory, EasyPayProviderApiFactory>();
            services.AddScoped<IEasyPayWebhookVerifier, EasyPayApiWebhookVerifier>();
            services.AddScoped<PayPalBuilder>();
            services.AddScoped<IMail, Mail>();
            services.Configure<InvoiceDownloadOptions>(
                configuration.GetSection(InvoiceDownloadOptions.SectionName));
            services.AddSingleton<IInvoiceDownloadTokenService, InvoiceDownloadTokenService>();
            services.AddRateLimiter(rateLimiterOptions =>
            {
                rateLimiterOptions.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                rateLimiterOptions.OnRejected = async (context, cancellationToken) =>
                {
                    HttpContext httpContext = context.HttpContext;
                    IStatusCodePagesFeature statusCodePages = httpContext.Features.Get<IStatusCodePagesFeature>();
                    if (statusCodePages != null)
                    {
                        statusCodePages.Enabled = false;
                    }

                    httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    httpContext.Response.ContentType = "text/plain; charset=utf-8";
                    httpContext.Response.Headers.CacheControl = "no-store";
                    IStringLocalizer<IdentitySharedResources> localizer = httpContext.RequestServices
                        .GetRequiredService<IStringLocalizer<IdentitySharedResources>>();
                    await httpContext.Response.WriteAsync(localizer["TooManyRequests"].Value, cancellationToken);
                };
                rateLimiterOptions.AddFixedWindowLimiter(
                    "invoice-download",
                    options =>
                    {
                        options.Window = TimeSpan.FromMinutes(1);
                        options.PermitLimit = 30;
                        options.QueueLimit = 0;
                    });
                rateLimiterOptions.AddPolicy(
                    "identity-login",
                    context => HttpMethods.IsPost(context.Request.Method)
                        ? RateLimitPartition.GetFixedWindowLimiter(
                            GetClientIpAddress(context.Connection.RemoteIpAddress),
                            _ => new FixedWindowRateLimiterOptions
                            {
                                AutoReplenishment = true,
                                PermitLimit = 12,
                                QueueLimit = 0,
                                Window = TimeSpan.FromMinutes(5),
                            })
                        : RateLimitPartition.GetNoLimiter("identity-login-page"));
                rateLimiterOptions.AddPolicy(
                    "admin-email-challenge",
                    context => RateLimitPartition.GetFixedWindowLimiter(
                        GetClientIpAddress(context.Connection.RemoteIpAddress),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            AutoReplenishment = true,
                            PermitLimit = 10,
                            QueueLimit = 0,
                            Window = TimeSpan.FromMinutes(5),
                        }));
            });
            return services;
        }

        private static string GetClientIpAddress(IPAddress address)
        {
            if (address == null)
            {
                return "unknown";
            }

            return address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : address.ToString();
        }
    }
}
