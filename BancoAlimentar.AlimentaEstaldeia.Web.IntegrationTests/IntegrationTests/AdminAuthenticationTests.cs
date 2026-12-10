// -----------------------------------------------------------------------
// <copyright file="AdminAuthenticationTests.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaldeia.Web.IntegrationTests.IntegrationTests
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Text.RegularExpressions;
    using System.Threading.Tasks;
    using AngleSharp.Html.Dom;
    using BancoAlimentar.AlimentaEstaIdeia.Testing.Common;
    using BancoAlimentar.AlimentaEstaIdeia.Web.TestHost;
    using Microsoft.AspNetCore.Mvc.Testing;
    using Microsoft.Extensions.DependencyInjection;
    using Xunit;

    /// <summary>
    /// Integration tests for the admin email step-up requirement.
    /// </summary>
    public class AdminAuthenticationTests : IClassFixture<CustomWebApplicationFactory>
    {
        private readonly CustomWebApplicationFactory factory;

        /// <summary>
        /// Initializes a new instance of the <see cref="AdminAuthenticationTests"/> class.
        /// </summary>
        /// <param name="factory">Web application factory.</param>
        public AdminAuthenticationTests(CustomWebApplicationFactory factory)
        {
            this.factory = factory;
        }

        /// <summary>
        /// Admin pages require a verified email code before access is granted.
        /// </summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        [Fact]
        public async Task Get_AdminPage_RequiresAndAcceptsEmailChallenge()
        {
            string email = $"admin-step-up-{Guid.NewGuid():N}@integration.test";
            const string password = IntegrationTestCredentials.DefaultPassword;
            using (var scope = this.factory.Services.CreateScope())
            {
                await IntegrationTestDataSeeder.EnsureSuperAdminUserAsync(scope.ServiceProvider, email, password);
            }

            using var client = this.factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
            });
            await WebTestAuthHelper.LoginAsync(client, email, password);

            using var adminResponse = await client.GetAsync("/Admin/ReloadSettings");

            Assert.Equal(HttpStatusCode.Redirect, adminResponse.StatusCode);
            Assert.Contains("/Identity/Account/AdminEmailChallenge", adminResponse.Headers.Location?.OriginalString);
            Assert.Contains("returnUrl", adminResponse.Headers.Location?.OriginalString);

            using var challengeResponse = await client.GetAsync(adminResponse.Headers.Location);
            challengeResponse.EnsureSuccessStatusCode();
            var challengeDocument = await HtmlHelpers.GetDocumentAsync(challengeResponse);
            var sendForm = (IHtmlFormElement)challengeDocument.QuerySelector("form[action*='handler=SendCode']");
            using var sendResponse = await client.SendAsync(
                sendForm,
                (IHtmlButtonElement)sendForm.QuerySelector("button[type='submit']"));
            sendResponse.EnsureSuccessStatusCode();

            var tracker = this.factory.Services.GetRequiredService<StubMailTracker>();
            Assert.Equal(email, tracker.LastRecipient);
            var codeMatch = Regex.Match(tracker.LastBody, @"\b\d{6}\b");
            Assert.True(codeMatch.Success, "The sent challenge email must contain a six-digit code.");

            var verifyDocument = await HtmlHelpers.GetDocumentAsync(sendResponse);
            var verifyForm = (IHtmlFormElement)verifyDocument.QuerySelector("form[action*='handler=VerifyCode']");
            using var verifyResponse = await client.SendAsync(
                verifyForm,
                (IHtmlButtonElement)verifyForm.QuerySelector("button[type='submit']"),
                new Dictionary<string, string>
                {
                    ["code"] = codeMatch.Value,
                });

            Assert.Equal(HttpStatusCode.Redirect, verifyResponse.StatusCode);
            Assert.Equal("/Admin/ReloadSettings", verifyResponse.Headers.Location?.OriginalString);

            using var verifiedAdminResponse = await client.GetAsync("/Admin/ReloadSettings");
            Assert.Equal(HttpStatusCode.OK, verifiedAdminResponse.StatusCode);
        }
    }
}
