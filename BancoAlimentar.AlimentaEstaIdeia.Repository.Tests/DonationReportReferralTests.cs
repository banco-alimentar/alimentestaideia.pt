// -----------------------------------------------------------------------
// <copyright file="DonationReportReferralTests.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.Tests
{
    using System;
    using System.Linq;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.DonationReport;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.DependencyInjection;
    using Xunit;

    /// <summary>
    /// Tests referral analytics included in donation report snapshots.
    /// </summary>
    public class DonationReportReferralTests : IClassFixture<ServicesFixture>
    {
        private readonly ServicesFixture fixture;

        /// <summary>
        /// Initializes a new instance of the <see cref="DonationReportReferralTests"/> class.
        /// </summary>
        /// <param name="fixture">Shared services fixture.</param>
        public DonationReportReferralTests(ServicesFixture fixture)
        {
            this.fixture = fixture;
        }

        /// <summary>
        /// Builds referral totals from referrals, donations, and UTC open events.
        /// </summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        [Fact]
        public async Task BuildSnapshotAsyncIncludesReferralPerformanceAndOpenEvolution()
        {
            ApplicationDbContext context = this.fixture.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            int initialReferralCount = await context.Referrals.CountAsync();
            int initialActiveReferralCount = await context.Referrals.CountAsync(referral => referral.Active);
            int initialInactiveReferralCount = initialReferralCount - initialActiveReferralCount;
            int initialDonationCount = await context.Donations
                .CountAsync(donation => donation.ReferralEntity != null);
            int initialPaidDonationCount = await context.Donations
                .CountAsync(donation => donation.ReferralEntity != null && donation.PaymentStatus == PaymentStatus.Payed);
            double initialPaidAmount = await context.Donations
                .Where(donation => donation.ReferralEntity != null && donation.PaymentStatus == PaymentStatus.Payed)
                .SumAsync(donation => (double?)donation.DonationAmount) ?? 0;

            var activeReferral = new Referral
            {
                Code = "report-test-" + Guid.NewGuid().ToString("N"),
                Name = "Report test referral",
                Active = true,
                IsPublic = true,
                CreateDate = new DateTime(2026, 1, 1),
            };
            var inactiveReferral = new Referral
            {
                Code = "report-test-inactive-" + Guid.NewGuid().ToString("N"),
                Name = "Inactive test referral",
                Active = false,
                CreateDate = new DateTime(2026, 1, 2),
            };
            await context.Referrals.AddRangeAsync(activeReferral, inactiveReferral);
            await context.SaveChangesAsync();

            await context.Donations.AddRangeAsync(
                new Donation
                {
                    ReferralEntity = activeReferral,
                    DonationDate = new DateTime(2026, 6, 1),
                    DonationAmount = 35,
                    PaymentStatus = PaymentStatus.Payed,
                },
                new Donation
                {
                    ReferralEntity = activeReferral,
                    DonationDate = new DateTime(2026, 6, 2),
                    DonationAmount = 12,
                    PaymentStatus = PaymentStatus.NotPayed,
                });
            await context.ReferralLinkOpens.AddRangeAsync(
                new ReferralLinkOpen
                {
                    ReferralId = activeReferral.Id,
                    OpenedAtUtc = new DateTime(2098, 1, 1, 9, 0, 0, DateTimeKind.Utc),
                },
                new ReferralLinkOpen
                {
                    ReferralId = activeReferral.Id,
                    OpenedAtUtc = new DateTime(2098, 1, 1, 10, 0, 0, DateTimeKind.Utc),
                });
            await context.SaveChangesAsync();

            var repository = new DonationReportRepository(
                context,
                this.fixture.ServiceProvider.GetRequiredService<DonationRepository>());

            DonationReportSnapshot snapshot = await repository.BuildSnapshotAsync("Test tenant");

            Assert.Equal(initialReferralCount + 2, snapshot.Referrals.ReferralCount);
            Assert.Equal(initialActiveReferralCount + 1, snapshot.Referrals.ActiveReferralCount);
            Assert.Equal(initialInactiveReferralCount + 1, snapshot.Referrals.InactiveReferralCount);
            Assert.Equal(initialDonationCount + 2, snapshot.Referrals.DonationCount);
            Assert.Equal(initialPaidDonationCount + 1, snapshot.Referrals.PaidDonationCount);
            Assert.Equal(initialPaidAmount + 35, snapshot.Referrals.TotalPaidAmount, 2);

            DonationReportReferralRow activeRow = Assert.Single(snapshot.Referrals.Referrals, row => row.ReferralId == activeReferral.Id);
            Assert.True(activeRow.Active);
            Assert.Equal(2, activeRow.DonationCount);
            Assert.Equal(1, activeRow.PaidDonationCount);
            Assert.Equal(2, activeRow.LinkOpenCount);
            Assert.Equal(35, activeRow.PaidAmount, 2);
            Assert.Equal(35, activeRow.AveragePaidAmount, 2);
            Assert.Equal(50, activeRow.ConversionPercent, 2);

            DonationReportReferralRow inactiveRow = Assert.Single(snapshot.Referrals.Referrals, row => row.ReferralId == inactiveReferral.Id);
            Assert.False(inactiveRow.Active);
            Assert.Equal(0, inactiveRow.LinkOpenCount);
            DonationReportReferralOpenPoint openPoint = Assert.Single(
                snapshot.Referrals.OpenEvolution,
                point => point.Date == new DateTime(2098, 1, 1));
            Assert.Equal(2, openPoint.Count);
        }
    }
}
