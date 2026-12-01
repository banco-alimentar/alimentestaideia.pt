// -----------------------------------------------------------------------
// <copyright file="UserActivity.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Admin.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Model.Identity;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// Login and registration activity report.
    /// </summary>
    public class UserActivityModel : PageModel
    {
        private readonly ApplicationDbContext dbContext;

        /// <summary>
        /// Initializes a new instance of the <see cref="UserActivityModel"/> class.
        /// </summary>
        /// <param name="dbContext">Application database context.</param>
        public UserActivityModel(ApplicationDbContext dbContext)
        {
            this.dbContext = dbContext;
        }

        /// <summary>
        /// Gets the most recent recorded login.
        /// </summary>
        public DateTime? LastLoginUtc { get; private set; }

        /// <summary>
        /// Gets the total recorded login events.
        /// </summary>
        public int TotalLogins { get; private set; }

        /// <summary>
        /// Gets the total registered, non-anonymous users.
        /// </summary>
        public int RegisteredUsers { get; private set; }

        /// <summary>
        /// Gets the login counts per hour.
        /// </summary>
        public IReadOnlyList<UserActivityPoint> LoginsPerHour { get; private set; } = Array.Empty<UserActivityPoint>();

        /// <summary>
        /// Gets the user registration counts per hour.
        /// </summary>
        public IReadOnlyList<UserActivityPoint> RegistrationsPerHour { get; private set; } = Array.Empty<UserActivityPoint>();

        /// <summary>
        /// Gets the login counts per day.
        /// </summary>
        public IReadOnlyList<UserActivityPoint> LoginsPerDay { get; private set; } = Array.Empty<UserActivityPoint>();

        /// <summary>
        /// Gets the user registration counts per day.
        /// </summary>
        public IReadOnlyList<UserActivityPoint> RegistrationsPerDay { get; private set; } = Array.Empty<UserActivityPoint>();

        /// <summary>
        /// Loads login and registration activity.
        /// </summary>
        /// <returns>The asynchronous operation.</returns>
        public async Task OnGetAsync()
        {
            DateTime now = DateTime.UtcNow;
            DateTime currentHour = new(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc);
            DateTime currentDay = new(now.Year, now.Month, now.Day, 0, 0, 0, DateTimeKind.Utc);
            DateTime hourlyStart = currentHour.AddHours(-23);
            DateTime dailyStart = currentDay.AddDays(-6);

            IQueryable<UserLoginEvent> loginEvents = this.dbContext.UserLoginEvents
                .AsNoTracking()
                .Where(login => !login.User.UserRoles.Any(userRole =>
                    userRole.Role.Name == nameof(UserRoles.Admin)
                    || userRole.Role.Name == nameof(UserRoles.SuperAdmin)));
            IQueryable<WebUser> registeredUsers = this.dbContext.Users
                .AsNoTracking()
                .Where(user => !user.IsAnonymous);

            this.TotalLogins = await loginEvents.CountAsync();
            this.RegisteredUsers = await registeredUsers.CountAsync();
            this.LastLoginUtc = await loginEvents
                .OrderByDescending(login => login.OccurredAtUtc)
                .Select(login => (DateTime?)login.OccurredAtUtc)
                .FirstOrDefaultAsync();

            List<DateTime> recentLogins = await loginEvents
                .Where(login => login.OccurredAtUtc >= dailyStart)
                .Select(login => login.OccurredAtUtc)
                .ToListAsync();
            List<DateTime> recentRegistrations = await registeredUsers
                .Where(user => user.RegisteredAtUtc.HasValue && user.RegisteredAtUtc >= dailyStart)
                .Select(user => user.RegisteredAtUtc.Value)
                .ToListAsync();

            this.LoginsPerHour = BuildHourlyPoints(recentLogins, hourlyStart);
            this.RegistrationsPerHour = BuildHourlyPoints(recentRegistrations, hourlyStart);
            this.LoginsPerDay = BuildDailyPoints(recentLogins, dailyStart);
            this.RegistrationsPerDay = BuildDailyPoints(recentRegistrations, dailyStart);
        }

        private static IReadOnlyList<UserActivityPoint> BuildHourlyPoints(List<DateTime> timestamps, DateTime start)
        {
            return Enumerable.Range(0, 24)
                .Select(offset =>
                {
                    DateTime bucket = start.AddHours(offset);
                    int count = timestamps.Count(value => value >= bucket && value < bucket.AddHours(1));
                    return new UserActivityPoint(bucket.ToString("HH:mm", CultureInfo.InvariantCulture), count);
                })
                .ToList();
        }

        private static IReadOnlyList<UserActivityPoint> BuildDailyPoints(List<DateTime> timestamps, DateTime start)
        {
            return Enumerable.Range(0, 7)
                .Select(offset =>
                {
                    DateTime bucket = start.AddDays(offset);
                    int count = timestamps.Count(value => value >= bucket && value < bucket.AddDays(1));
                    return new UserActivityPoint(bucket.ToString("dd/MM", CultureInfo.InvariantCulture), count);
                })
                .ToList();
        }
    }
}
