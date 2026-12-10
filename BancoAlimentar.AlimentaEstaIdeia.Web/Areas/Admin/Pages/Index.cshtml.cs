// -----------------------------------------------------------------------
// <copyright file="Index.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Admin.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// Index page model.
    /// </summary>
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext dbContext;
        private readonly AdminNotificationService notificationService;

        /// <summary>
        /// Initializes a new instance of the <see cref="IndexModel"/> class.
        /// </summary>
        /// <param name="dbContext">Application database context.</param>
        /// <param name="notificationService">Admin notification service.</param>
        public IndexModel(ApplicationDbContext dbContext, AdminNotificationService notificationService)
        {
            this.dbContext = dbContext;
            this.notificationService = notificationService;
        }

        /// <summary>
        /// Gets the latest completed donation timestamp.
        /// </summary>
        public DateTime? LatestCompletedDonation { get; private set; }

        /// <summary>
        /// Gets donations grouped into the last 24 hourly buckets.
        /// </summary>
        public IReadOnlyList<DonationActivityPoint> HourlyDonations { get; private set; } = Array.Empty<DonationActivityPoint>();

        /// <summary>
        /// Gets donations grouped into the last seven calendar days.
        /// </summary>
        public IReadOnlyList<DonationActivityPoint> DailyDonations { get; private set; } = Array.Empty<DonationActivityPoint>();

        /// <summary>Gets the number of unread admin notifications.</summary>
        public int UnreadAdminNotificationCount { get; private set; }

        /// <summary>
        /// Execute the get operation.
        /// </summary>
        public async Task OnGetAsync()
        {
            this.UnreadAdminNotificationCount = await this.notificationService.GetUnreadCountAsync();
            DateTime now = DateTime.UtcNow;
            DateTime currentHour = new(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc);
            DateTime currentDay = new(now.Year, now.Month, now.Day, 0, 0, 0, DateTimeKind.Utc);
            IQueryable<Donation> completedDonations = this.dbContext.Donations
                .Where(donation => donation.PaymentStatus == PaymentStatus.Payed
                    && donation.ConfirmedPayment != null
                    && donation.ConfirmedPayment.Completed.HasValue);

            this.LatestCompletedDonation = await completedDonations
                .OrderByDescending(donation => donation.ConfirmedPayment.Completed)
                .Select(donation => donation.ConfirmedPayment.Completed)
                .FirstOrDefaultAsync();
            if (this.LatestCompletedDonation.HasValue)
            {
                this.LatestCompletedDonation = DateTime.SpecifyKind(this.LatestCompletedDonation.Value, DateTimeKind.Utc);
            }

            DateTime hourlyStart = currentHour.AddHours(-23);
            DateTime dailyStart = currentDay.AddDays(-6);
            List<DateTime> completedTimes = await completedDonations
                .Where(donation => donation.ConfirmedPayment.Completed >= dailyStart)
                .Select(donation => donation.ConfirmedPayment.Completed.Value)
                .ToListAsync();

            this.HourlyDonations = Enumerable.Range(0, 24)
                .Select(offset =>
                {
                    DateTime bucket = hourlyStart.AddHours(offset);
                    int count = completedTimes.Count(completed =>
                        completed >= bucket && completed < bucket.AddHours(1));
                    return new DonationActivityPoint(bucket, bucket.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), count);
                })
                .ToList();

            this.DailyDonations = Enumerable.Range(0, 7)
                .Select(offset =>
                {
                    DateTime bucket = dailyStart.AddDays(offset);
                    int count = completedTimes.Count(completed =>
                        completed >= bucket && completed < bucket.AddDays(1));
                    return new DonationActivityPoint(bucket, bucket.ToString("dd/MM", System.Globalization.CultureInfo.InvariantCulture), count);
                })
                .ToList();
        }
    }
}
