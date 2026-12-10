// -----------------------------------------------------------------------
// <copyright file="WebTestAuthHelper.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.TestHost
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Net.Http;
    using System.Text.RegularExpressions;
    using System.Threading.Tasks;
    using AngleSharp.Html.Dom;
    using BancoAlimentar.AlimentaEstaIdeia.Model.Identity;
    using BancoAlimentar.AlimentaEstaIdeia.Testing.Common;
    using Microsoft.AspNetCore.Identity;
    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.Extensions.DependencyInjection;

    /// <summary>
    /// Signs in users through the Identity UI for integration tests.
    /// </summary>
    public static class WebTestAuthHelper
    {
        /// <summary>
        /// Creates an HTTP client and signs in with the given credentials.
        /// </summary>
        /// <param name="factory">Web application factory.</param>
        /// <param name="email">User email.</param>
        /// <param name="password">User password.</param>
        /// <param name="allowAutoRedirect">Whether to follow redirects.</param>
        /// <returns>Authenticated HTTP client.</returns>
        public static async Task<HttpClient> CreateAuthenticatedClientAsync(
            WebApplicationFactory<Program> factory,
            string email,
            string password,
            bool allowAutoRedirect = true)
        {
            var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = allowAutoRedirect,
            });
            await LoginAsync(client, email, password);
            await CompleteAdminEmailChallengeIfRequiredAsync(factory, client, email);
            return client;
        }

        /// <summary>
        /// Signs in through the login page form.
        /// </summary>
        /// <param name="client">HTTP client.</param>
        /// <param name="email">User email.</param>
        /// <param name="password">User password.</param>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        public static async Task LoginAsync(HttpClient client, string email, string password)
        {
            var loginPage = await client.GetAsync("/Identity/Account/Login");
            loginPage.EnsureSuccessStatusCode();
            var content = await HtmlHelpers.GetDocumentAsync(loginPage);
            var response = await client.SendAsync(
                (IHtmlFormElement)content.QuerySelector("form[id='account']"),
                (IHtmlButtonElement)content.QuerySelector("button[id='loginBtn']"),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = email,
                    ["Input.Password"] = password,
                });
            if (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.Redirect)
            {
                response.EnsureSuccessStatusCode();
            }
        }

        private static async Task CompleteAdminEmailChallengeIfRequiredAsync(
            WebApplicationFactory<Program> factory,
            HttpClient client,
            string email)
        {
            using (var scope = factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<WebUser>>();
                var user = await userManager.FindByEmailAsync(email);
                if (user == null
                    || (!await userManager.IsInRoleAsync(user, "Admin")
                        && !await userManager.IsInRoleAsync(user, "Manager")
                        && !await userManager.IsInRoleAsync(user, "SuperAdmin")))
                {
                    return;
                }
            }

            var challengePage = await client.GetAsync("/Identity/Account/AdminEmailChallenge?returnUrl=%2FAdmin");
            challengePage.EnsureSuccessStatusCode();
            var challengeDocument = await HtmlHelpers.GetDocumentAsync(challengePage);
            var sendCodeForm = (IHtmlFormElement)challengeDocument.QuerySelector(
                "form[action*='handler=SendCode']");
            if (sendCodeForm == null)
            {
                throw new InvalidOperationException("The admin email challenge form was not rendered for an admin user.");
            }

            var sendCodeResponse = await client.SendAsync(
                sendCodeForm,
                (IHtmlButtonElement)sendCodeForm.QuerySelector("button[type='submit']"));
            sendCodeResponse.EnsureSuccessStatusCode();

            var tracker = factory.Services.GetRequiredService<StubMailTracker>();
            var codeMatch = Regex.Match(tracker.LastBody, @"\b\d{6}\b");
            if (!codeMatch.Success || tracker.LastRecipient != email)
            {
                throw new InvalidOperationException("The admin email challenge code was not captured by the integration test mail stub.");
            }

            var verifyDocument = await HtmlHelpers.GetDocumentAsync(sendCodeResponse);
            var verifyCodeForm = (IHtmlFormElement)verifyDocument.QuerySelector(
                "form[action*='handler=VerifyCode']");
            var verifyResponse = await client.SendAsync(
                verifyCodeForm,
                (IHtmlButtonElement)verifyCodeForm.QuerySelector("button[type='submit']"),
                new Dictionary<string, string>
                {
                    ["code"] = codeMatch.Value,
                });
            if (verifyResponse.StatusCode != HttpStatusCode.Redirect)
            {
                verifyResponse.EnsureSuccessStatusCode();
            }

            tracker.ResetSendMailTracking();
        }
    }
}
