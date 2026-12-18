// -----------------------------------------------------------------------
// <copyright file="AdminNotificationsTests.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaldeia.Web.IntegrationTests.IntegrationTests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Testing.Common;
    using BancoAlimentar.AlimentaEstaIdeia.Web.TestHost;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.DependencyInjection;
    using Xunit;

    /// <summary>Integration tests for bulk actions in the admin notification inbox.</summary>
    public class AdminNotificationsTests : IClassFixture<CustomWebApplicationFactory>
    {
        private const string AdminEmail = "admin-notifications-bulk@test.com";
        private const string Password = IntegrationTestCredentials.DefaultPassword;
        private readonly CustomWebApplicationFactory factory;

        /// <summary>Initializes a new instance of the <see cref="AdminNotificationsTests"/> class.</summary>
        /// <param name="factory">Web application factory.</param>
        public AdminNotificationsTests(CustomWebApplicationFactory factory)
        {
            this.factory = factory;
        }

        /// <summary>Marks only the selected notifications on the current page as read.</summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        [Fact]
        public async Task BulkMarkRead_UpdatesOnlySelectedNotifications()
        {
            List<int> notificationIds = await this.SeedNotificationsAsync();
            HttpClient client = await this.CreateAuthenticatedClientAsync();
            string antiForgeryToken = await this.GetBulkFormTokenAsync(client);

            using var form = this.CreateBulkForm(antiForgeryToken, notificationIds[0], notificationIds[1]);
            using var response = await client.PostAsync("/Admin/Notifications?handler=BulkMarkRead", form);
            response.EnsureSuccessStatusCode();

            using var scope = this.factory.Services.CreateScope();
            ApplicationDbContext context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            List<AdminNotification> notifications = await context.AdminNotifications.AsNoTracking()
                .Where(item => notificationIds.Contains(item.Id))
                .OrderBy(item => item.Id)
                .ToListAsync();
            Assert.Equal(3, notifications.Count);
            Assert.True(notifications[0].IsRead);
            Assert.True(notifications[1].IsRead);
            Assert.False(notifications[2].IsRead);
        }

        /// <summary>Deletes only the selected notifications on the current page.</summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        [Fact]
        public async Task BulkDelete_RemovesOnlySelectedNotifications()
        {
            List<int> notificationIds = await this.SeedNotificationsAsync();
            HttpClient client = await this.CreateAuthenticatedClientAsync();
            string antiForgeryToken = await this.GetBulkFormTokenAsync(client);

            using var form = this.CreateBulkForm(antiForgeryToken, notificationIds[0], notificationIds[1]);
            using var response = await client.PostAsync("/Admin/Notifications?handler=BulkDelete", form);
            response.EnsureSuccessStatusCode();

            using var scope = this.factory.Services.CreateScope();
            ApplicationDbContext context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            List<int> remainingIds = await context.AdminNotifications.AsNoTracking()
                .Where(item => notificationIds.Contains(item.Id))
                .Select(item => item.Id)
                .ToListAsync();
            Assert.Equal(new[] { notificationIds[2] }, remainingIds);
        }

        /// <summary>Ignores submitted notification IDs that are not visible on the current page.</summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        [Fact]
        public async Task BulkMarkRead_IgnoresIdsOutsideCurrentPage()
        {
            List<int> notificationIds = await this.SeedNotificationsAsync(26);
            HttpClient client = await this.CreateAuthenticatedClientAsync();
            string antiForgeryToken = await this.GetBulkFormTokenAsync(client);

            using var form = this.CreateBulkForm(antiForgeryToken, notificationIds[0]);
            using var response = await client.PostAsync("/Admin/Notifications?handler=BulkMarkRead", form);
            response.EnsureSuccessStatusCode();

            using var scope = this.factory.Services.CreateScope();
            ApplicationDbContext context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            AdminNotification notification = await context.AdminNotifications.AsNoTracking()
                .FirstAsync(item => item.Id == notificationIds[0]);
            Assert.False(notification.IsRead);
        }

        private async Task<List<int>> SeedNotificationsAsync(int count = 3)
        {
            using var scope = this.factory.Services.CreateScope();
            ApplicationDbContext context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            DateTime createdAtUtc = DateTime.UtcNow.AddDays(1);
            var notifications = Enumerable.Range(0, count)
                .Select(index => new AdminNotification
                {
                    Type = AdminNotificationType.InternalServerError,
                    Title = $"Bulk notification {Guid.NewGuid():N}",
                    Details = "Seeded notification for bulk-action integration tests.",
                    CreatedAtUtc = createdAtUtc.AddSeconds(index),
                    IsRead = false,
                    IdempotencyKey = $"bulk-test:{Guid.NewGuid():N}",
                })
                .ToList();
            context.AdminNotifications.AddRange(notifications);
            await context.SaveChangesAsync();
            await IntegrationTestDataSeeder.EnsureAdminUserAsync(
                scope.ServiceProvider,
                AdminEmail,
                Password);
            return notifications.Select(item => item.Id).ToList();
        }

        private Task<HttpClient> CreateAuthenticatedClientAsync()
        {
            return WebTestAuthHelper.CreateAuthenticatedClientAsync(
                this.factory,
                AdminEmail,
                Password);
        }

        private async Task<string> GetBulkFormTokenAsync(HttpClient client)
        {
            using var response = await client.GetAsync("/Admin/Notifications");
            response.EnsureSuccessStatusCode();
            string html = await response.Content.ReadAsStringAsync();
            const string formMarker = "id=\"bulkNotificationsForm\"";
            int formIndex = html.IndexOf(formMarker, StringComparison.Ordinal);
            Assert.True(formIndex >= 0, "The bulk notification form was not rendered.");
            Assert.Contains("id=\"selectAllNotifications\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"selectUnreadNotifications\"", html, StringComparison.Ordinal);
            Assert.Contains("handler=BulkMarkRead", html, StringComparison.Ordinal);
            Assert.Contains("handler=BulkDelete", html, StringComparison.Ordinal);
            const string tokenMarker = "name=\"__RequestVerificationToken\"";
            int tokenIndex = html.IndexOf(tokenMarker, formIndex, StringComparison.Ordinal);
            Assert.True(tokenIndex >= 0, "The bulk notification form did not contain an antiforgery token.");
            const string valueMarker = "value=\"";
            int valueIndex = html.IndexOf(valueMarker, tokenIndex, StringComparison.Ordinal);
            Assert.True(valueIndex >= 0, "The antiforgery token did not have a value.");
            valueIndex += valueMarker.Length;
            int valueEnd = html.IndexOf('"', valueIndex);
            Assert.True(valueEnd > valueIndex, "The antiforgery token value was empty.");
            return html.Substring(valueIndex, valueEnd - valueIndex);
        }

        private FormUrlEncodedContent CreateBulkForm(string antiForgeryToken, params int[] ids)
        {
            var fields = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("__RequestVerificationToken", antiForgeryToken),
                new KeyValuePair<string, string>("PageIndex", "1"),
            };
            fields.AddRange(ids.Select(id => new KeyValuePair<string, string>("SelectedNotificationIds", id.ToString())));
            return new FormUrlEncodedContent(fields);
        }
    }
}
