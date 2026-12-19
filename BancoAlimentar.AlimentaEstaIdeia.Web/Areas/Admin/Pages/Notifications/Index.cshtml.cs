// -----------------------------------------------------------------------
// <copyright file="Index.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Admin.Pages.Notifications
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel.DataAnnotations;
    using System.Linq;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.EntityFrameworkCore;

    /// <summary>Lists and manages tenant admin notifications.</summary>
    public class IndexModel : PageModel
    {
        private const int PageSize = 25;
        private readonly ApplicationDbContext context;
        private readonly AdminNotificationService notificationService;

        /// <summary>Initializes a new instance of the <see cref="IndexModel"/> class.</summary>
        /// <param name="context">Tenant application database context.</param>
        /// <param name="notificationService">Admin notification service.</param>
        public IndexModel(ApplicationDbContext context, AdminNotificationService notificationService)
        {
            this.context = context;
            this.notificationService = notificationService;
        }

        /// <summary>Gets or sets the current page index.</summary>
        [BindProperty(SupportsGet = true)]
        public int PageIndex { get; set; } = 1;

        /// <summary>Gets or sets the notification identifiers selected on the current page.</summary>
        [BindProperty]
        public IList<int> SelectedNotificationIds { get; set; } = new List<int>();

        /// <summary>Gets the visible notifications.</summary>
        public IList<AdminNotification> Notifications { get; private set; } = new List<AdminNotification>();

        /// <summary>Gets the count of unread notifications.</summary>
        public int UnreadCount { get; private set; }

        /// <summary>Gets or sets the notification settings form.</summary>
        [BindProperty]
        public AdminNotificationSettings Settings { get; set; } = new();

        /// <summary>Gets or sets the success message key.</summary>
        [TempData]
        public string StatusMessage { get; set; }

        /// <summary>Loads notifications and settings.</summary>
        public async Task OnGetAsync()
        {
            this.PageIndex = Math.Max(1, this.PageIndex);
            IQueryable<AdminNotification> query = this.context.AdminNotifications.AsNoTracking();
            int totalCount = await query.CountAsync();
            int totalPages = (int)Math.Ceiling(totalCount / (double)PageSize);
            if (totalPages > 0)
            {
                this.PageIndex = Math.Min(this.PageIndex, totalPages);
            }

            this.Notifications = await query
                .OrderByDescending(item => item.CreatedAtUtc)
                .ThenByDescending(item => item.Id)
                .Skip((this.PageIndex - 1) * PageSize)
                .Take(PageSize)
                .ToListAsync();
            this.UnreadCount = await this.notificationService.GetUnreadCountAsync();
            this.Settings = await this.notificationService.GetSettingsAsync();
        }

        /// <summary>Marks one notification as read.</summary>
        /// <param name="id">Notification identifier.</param>
        /// <returns>The notification page response.</returns>
        public Task<IActionResult> OnPostMarkReadAsync(int id)
        {
            return this.UpdateReadStateAsync(id, isRead: true);
        }

        /// <summary>Marks one notification as unread.</summary>
        /// <param name="id">Notification identifier.</param>
        /// <returns>The notification page response.</returns>
        public Task<IActionResult> OnPostMarkUnreadAsync(int id)
        {
            return this.UpdateReadStateAsync(id, isRead: false);
        }

        /// <summary>Deletes one notification.</summary>
        /// <param name="id">Notification identifier.</param>
        /// <returns>The notification page response.</returns>
        public async Task<IActionResult> OnPostDeleteAsync(int id)
        {
            AdminNotification item = await this.context.AdminNotifications.FirstOrDefaultAsync(value => value.Id == id);
            if (item != null)
            {
                this.context.AdminNotifications.Remove(item);
                await this.context.SaveChangesAsync();
            }

            return this.RedirectToPage(new { this.PageIndex });
        }

        /// <summary>Marks the selected notifications on the current page as read.</summary>
        /// <returns>The notification page response.</returns>
        public async Task<IActionResult> OnPostBulkMarkReadAsync()
        {
            List<AdminNotification> selectedNotifications = await this.GetSelectedNotificationsAsync();
            foreach (AdminNotification notification in selectedNotifications)
            {
                notification.IsRead = true;
            }

            if (selectedNotifications.Count > 0)
            {
                await this.context.SaveChangesAsync();
                this.StatusMessage = "AdminNotificationsBulkMarkedRead";
            }

            return this.RedirectToPage(new { this.PageIndex });
        }

        /// <summary>Deletes the selected notifications on the current page.</summary>
        /// <returns>The notification page response.</returns>
        public async Task<IActionResult> OnPostBulkDeleteAsync()
        {
            List<AdminNotification> selectedNotifications = await this.GetSelectedNotificationsAsync();
            if (selectedNotifications.Count > 0)
            {
                this.context.AdminNotifications.RemoveRange(selectedNotifications);
                await this.context.SaveChangesAsync();
                this.StatusMessage = "AdminNotificationsBulkDeleted";
            }

            return this.RedirectToPage(new { this.PageIndex });
        }

        /// <summary>Saves the recipient and independent notification email preferences.</summary>
        /// <returns>The notification page response.</returns>
        public async Task<IActionResult> OnPostSettingsAsync()
        {
            if (!string.IsNullOrWhiteSpace(this.Settings.EmailAddress)
                && !new EmailAddressAttribute().IsValid(this.Settings.EmailAddress))
            {
                this.ModelState.AddModelError("Settings.EmailAddress", "Enter a valid email address.");
            }

            if (!this.ModelState.IsValid)
            {
                AdminNotificationSettings submittedSettings = this.Settings;
                await this.OnGetAsync();
                this.Settings = submittedSettings;
                return this.Page();
            }

            await this.notificationService.SaveSettingsAsync(this.Settings);
            this.StatusMessage = "AdminNotificationSettingsSaved";
            return this.RedirectToPage(new { this.PageIndex });
        }

        private async Task<IActionResult> UpdateReadStateAsync(int id, bool isRead)
        {
            AdminNotification item = await this.context.AdminNotifications.FirstOrDefaultAsync(value => value.Id == id);
            if (item != null)
            {
                item.IsRead = isRead;
                await this.context.SaveChangesAsync();
            }

            return this.RedirectToPage(new { this.PageIndex });
        }

        private async Task<List<AdminNotification>> GetSelectedNotificationsAsync()
        {
            int totalCount = await this.context.AdminNotifications.CountAsync();
            int totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)PageSize));
            this.PageIndex = Math.Clamp(this.PageIndex, 1, totalPages);
            List<int> requestedIds = (this.SelectedNotificationIds ?? new List<int>())
                .Where(id => id > 0)
                .Distinct()
                .Take(PageSize)
                .ToList();
            if (requestedIds.Count == 0)
            {
                return new List<AdminNotification>();
            }

            List<int> visibleIds = await this.context.AdminNotifications
                .AsNoTracking()
                .OrderByDescending(item => item.CreatedAtUtc)
                .ThenByDescending(item => item.Id)
                .Skip((this.PageIndex - 1) * PageSize)
                .Take(PageSize)
                .Select(item => item.Id)
                .ToListAsync();
            List<int> selectedVisibleIds = requestedIds.Intersect(visibleIds).ToList();
            return selectedVisibleIds.Count == 0
                ? new List<AdminNotification>()
                : await this.context.AdminNotifications
                    .Where(item => selectedVisibleIds.Contains(item.Id))
                    .ToListAsync();
        }
    }
}
