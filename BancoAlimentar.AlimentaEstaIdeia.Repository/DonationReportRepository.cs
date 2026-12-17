// -----------------------------------------------------------------------
// <copyright file="DonationReportRepository.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.DonationReport;
    using BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.UserLoginReport;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// Builds aggregated donation analytics for static reporting.
    /// </summary>
    public class DonationReportRepository
    {
        private static readonly CultureInfo PtCulture = CultureInfo.GetCultureInfo("pt-PT");
        private static readonly DayOfWeek[] WeekdayOrder =
        {
            DayOfWeek.Monday,
            DayOfWeek.Tuesday,
            DayOfWeek.Wednesday,
            DayOfWeek.Thursday,
            DayOfWeek.Friday,
            DayOfWeek.Saturday,
            DayOfWeek.Sunday,
        };

        private readonly ApplicationDbContext dbContext;
        private readonly DonationRepository donationRepository;

        /// <summary>
        /// Initializes a new instance of the <see cref="DonationReportRepository"/> class.
        /// </summary>
        /// <param name="dbContext">Application database context.</param>
        /// <param name="donationRepository">Donation repository for payment helpers.</param>
        public DonationReportRepository(ApplicationDbContext dbContext, DonationRepository donationRepository)
        {
            this.dbContext = dbContext;
            this.donationRepository = donationRepository;
        }

        /// <summary>
        /// Builds a full analytics snapshot for the active campaign reporting window.
        /// </summary>
        /// <param name="tenantDisplayName">Tenant label shown on reports.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Aggregated snapshot.</returns>
        public async Task<DonationReportSnapshot> BuildSnapshotAsync(
            string tenantDisplayName,
            CancellationToken cancellationToken = default)
        {
            string campaignLabel = "Todas as campanhas";

            List<Donation> allDonationEntities = await this.dbContext.Donations
                .AsNoTracking()
                .Include(d => d.Campaign)
                .Include(d => d.FoodBank)
                .Include(d => d.ConfirmedPayment)
                .Include(d => d.User)
                .ToListAsync(cancellationToken);

            List<DonationProjection> allCampaignDonations = allDonationEntities.Select(this.MapDonation).ToList();

            List<DonationItemProjection> allItems = await this.dbContext.DonationItems
                .AsNoTracking()
                .Include(i => i.ProductCatalogue)
                .Include(i => i.Donation)
                .ThenInclude(d => d.Campaign)
                .Include(i => i.Donation)
                .ThenInclude(d => d.FoodBank)
                .Where(i => i.Donation.PaymentStatus == PaymentStatus.Payed)
                .Select(i => new DonationItemProjection
                {
                    DonationId = i.Donation.Id,
                    CampaignId = i.Donation.CampaignId,
                    CampaignName = i.Donation.Campaign != null
                        ? i.Donation.Campaign.Number
                        : i.Donation.CampaignName ?? "(sem campanha)",
                    FoodBankId = i.Donation.FoodBank != null ? i.Donation.FoodBank.Id : 0,
                    FoodBankName = i.Donation.FoodBank != null ? i.Donation.FoodBank.Name : "(não atribuído)",
                    ProductName = i.ProductCatalogue.Name,
                    UnitOfMeasure = i.ProductCatalogue.UnitOfMeasure,
                    Quantity = i.Quantity,
                    LineValue = i.Quantity * i.Price,
                })
                .ToListAsync(cancellationToken);

            List<SubscriptionProjection> subscriptionProjections = await this.LoadSubscriptionProjectionsAsync(cancellationToken);
            List<Campaign> campaigns = await this.dbContext.Campaigns.AsNoTracking().ToListAsync(cancellationToken);
            Campaign defaultCampaign = campaigns.FirstOrDefault(c => c.IsDefaultCampaign);
            this.AssociateNullCampaignsWithDefault(allCampaignDonations, allItems, subscriptionProjections, defaultCampaign);
            DateTime generatedAtUtc = DateTime.UtcNow;

            DateTime periodStart = allCampaignDonations.Count == 0
                ? DateTime.MinValue
                : allCampaignDonations.Min(d => d.DonationDate);
            DateTime periodEnd = allCampaignDonations.Count == 0
                ? DateTime.UtcNow
                : allCampaignDonations.Max(d => d.DonationDate);

            var snapshot = new DonationReportSnapshot
            {
                GeneratedAtUtc = generatedAtUtc,
                TenantDisplayName = tenantDisplayName,
                PeriodStart = periodStart,
                PeriodEnd = periodEnd,
                CampaignLabel = campaignLabel,
            };

            snapshot.Summary = this.BuildSummary(allCampaignDonations, allItems);
            snapshot.DailyTrend = this.BuildDailyTrend(allCampaignDonations);
            snapshot.OfficialPeriodDailyEvolution = this.BuildOfficialPeriodDailyEvolution(allCampaignDonations, campaigns);
            snapshot.Campaigns = this.BuildCampaignRows(allCampaignDonations);
            snapshot.Donors = this.BuildDonorsByCampaignAndFoodBank(allCampaignDonations);
            snapshot.FoodBanks = this.BuildFoodBankRows(allCampaignDonations, allItems, snapshot.Summary.TotalPaidAmount);
            snapshot.Products = this.BuildProductRows(allItems);
            snapshot.Payments = this.BuildPaymentRows(allCampaignDonations);
            snapshot.PaymentStatuses = this.BuildStatusRows(allCampaignDonations);
            snapshot.FoodBankByProduct = this.BuildFoodBankProductCross(allItems);
            snapshot.CampaignByPayment = this.BuildCampaignPaymentCross(allCampaignDonations);
            snapshot.FoodBankByPayment = this.BuildFoodBankPaymentCross(allCampaignDonations);
            snapshot.Filters = this.BuildFilterPayload(
                allCampaignDonations,
                allItems,
                subscriptionProjections,
                campaigns,
                generatedAtUtc);
            snapshot.TemporalAnalysis = this.BuildTemporalAnalysis(allCampaignDonations);
            snapshot.Subscriptions = this.BuildSubscriptionSection(
                subscriptionProjections,
                campaignId: null,
                allCampaigns: true,
                forecastStart: generatedAtUtc,
                forecastEnd: this.ResolveForecastEnd(campaignId: null, campaigns, useAllItems: true, generatedAtUtc));
            snapshot.Referrals = await this.BuildReferralSectionAsync(cancellationToken);

            await this.EnrichUserLoginsAsync(snapshot, cancellationToken);

            return snapshot;
        }

        private async Task<DonationReportReferralSection> BuildReferralSectionAsync(CancellationToken cancellationToken)
        {
            List<DonationReportReferralRow> referrals = await this.dbContext.Referrals
                .AsNoTracking()
                .Select(referral => new DonationReportReferralRow
                {
                    ReferralId = referral.Id,
                    Active = referral.Active,
                    IsPublic = referral.IsPublic,
                    CreateDate = referral.CreateDate,
                })
                .ToListAsync(cancellationToken);

            var donationMetrics = await this.dbContext.Donations
                .AsNoTracking()
                .Where(donation => donation.ReferralEntity != null)
                .GroupBy(donation => donation.ReferralEntity.Id)
                .Select(group => new
                {
                    ReferralId = group.Key,
                    DonationCount = group.Count(),
                    PaidDonationCount = group.Count(donation => donation.PaymentStatus == PaymentStatus.Payed),
                    PaidAmount = group
                        .Where(donation => donation.PaymentStatus == PaymentStatus.Payed)
                        .Sum(donation => (double?)donation.DonationAmount) ?? 0,
                })
                .ToListAsync(cancellationToken);

            Dictionary<int, int> openCountsByReferral = await this.dbContext.ReferralLinkOpens
                .AsNoTracking()
                .GroupBy(open => open.ReferralId)
                .Select(group => new { ReferralId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(group => group.ReferralId, group => group.Count, cancellationToken);

            List<DonationReportReferralOpenPoint> openEvolution = await this.dbContext.ReferralLinkOpens
                .AsNoTracking()
                .GroupBy(open => open.OpenedAtUtc.Date)
                .Select(group => new DonationReportReferralOpenPoint
                {
                    Date = group.Key,
                    Count = group.Count(),
                })
                .OrderBy(point => point.Date)
                .ToListAsync(cancellationToken);

            Dictionary<int, DonationReportReferralRow> referralsById = referrals.ToDictionary(referral => referral.ReferralId);
            foreach (var metric in donationMetrics)
            {
                if (referralsById.TryGetValue(metric.ReferralId, out DonationReportReferralRow? referral))
                {
                    referral.DonationCount = metric.DonationCount;
                    referral.PaidDonationCount = metric.PaidDonationCount;
                    referral.PaidAmount = metric.PaidAmount;
                }
            }

            foreach (DonationReportReferralRow referral in referrals)
            {
                referral.LinkOpenCount = openCountsByReferral.TryGetValue(referral.ReferralId, out int openCount)
                    ? openCount
                    : 0;
            }

            return new DonationReportReferralSection
            {
                ReferralCount = referrals.Count,
                ActiveReferralCount = referrals.Count(referral => referral.Active),
                InactiveReferralCount = referrals.Count(referral => !referral.Active),
                DonationCount = referrals.Sum(referral => referral.DonationCount),
                PaidDonationCount = referrals.Sum(referral => referral.PaidDonationCount),
                TotalLinkOpenCount = referrals.Sum(referral => referral.LinkOpenCount),
                TotalPaidAmount = referrals.Sum(referral => referral.PaidAmount),
                Referrals = referrals,
                OpenEvolution = openEvolution,
            };
        }

        private async Task<List<SubscriptionProjection>> LoadSubscriptionProjectionsAsync(
            CancellationToken cancellationToken)
        {
            List<SubscriptionDonations> links = await this.dbContext.SubscriptionDonations
                .AsNoTracking()
                .Include(link => link.Subscription)
                    .ThenInclude(subscription => subscription.InitialDonation)
                .Include(link => link.Donation)
                .Where(link => link.Subscription != null && !link.Subscription.IsDeleted)
                .ToListAsync(cancellationToken);

            return links
                .GroupBy(link => link.Subscription.Id)
                .Select(group =>
                {
                    Subscription subscription = group.First().Subscription;
                    return new SubscriptionProjection
                    {
                        Id = subscription.Id,
                        PublicId = subscription.PublicId,
                        Status = subscription.Status,
                        Frequency = subscription.Frequency,
                        Created = subscription.Created,
                        StartTime = subscription.StartTime,
                        ExpirationTime = subscription.ExpirationTime,
                        InitialDonationCampaignId = subscription.InitialDonation?.CampaignId,
                        Donations = group
                            .Where(link => link.Donation != null)
                            .Select(link => new LinkedDonationProjection
                            {
                                DonationId = link.Donation.Id,
                                CampaignId = link.Donation.CampaignId,
                                PaymentStatus = link.Donation.PaymentStatus,
                                DonationAmount = link.Donation.DonationAmount,
                                DonationDate = link.Donation.DonationDate,
                            })
                            .ToList(),
                    };
                })
                .ToList();
        }

        private DonationReportSubscriptionSection BuildSubscriptionSection(
            List<SubscriptionProjection> subscriptions,
            int? campaignId,
            bool allCampaigns,
            DateTime forecastStart,
            DateTime? forecastEnd)
        {
            List<SubscriptionProjection> scopedSubscriptions;
            if (allCampaigns)
            {
                scopedSubscriptions = subscriptions;
            }
            else
            {
                scopedSubscriptions = subscriptions
                    .Select(subscription =>
                    {
                        List<LinkedDonationProjection> scopedDonations = campaignId.HasValue
                            ? subscription.Donations
                                .Where(donation => donation.CampaignId == campaignId.Value)
                                .ToList()
                            : subscription.Donations
                                .Where(donation => !donation.CampaignId.HasValue)
                                .ToList();

                        if (scopedDonations.Count == 0)
                        {
                            return null;
                        }

                        return new SubscriptionProjection
                        {
                            Id = subscription.Id,
                            PublicId = subscription.PublicId,
                            Status = subscription.Status,
                            Frequency = subscription.Frequency,
                            Created = subscription.Created,
                            StartTime = subscription.StartTime,
                            ExpirationTime = subscription.ExpirationTime,
                            Donations = scopedDonations,
                        };
                    })
                    .Where(subscription => subscription != null)
                    .ToList();
            }

            return this.BuildSubscriptionSectionFromScoped(scopedSubscriptions, forecastStart, forecastEnd);
        }

        private DonationReportSubscriptionSection BuildSubscriptionSectionFromScoped(
            List<SubscriptionProjection> scopedSubscriptions,
            DateTime forecastStart,
            DateTime? forecastEnd)
        {
            List<LinkedDonationProjection> scopedPaidDonations = scopedSubscriptions
                .SelectMany(subscription => subscription.Donations)
                .Where(donation => donation.PaymentStatus == PaymentStatus.Payed)
                .ToList();

            var section = new DonationReportSubscriptionSection
            {
                TotalPaidAmount = scopedPaidDonations.Sum(donation => donation.DonationAmount),
                PaidDonationCount = scopedPaidDonations.Count,
                SubscriptionCount = scopedSubscriptions.Count,
                ForecastPeriodStart = forecastEnd.HasValue ? forecastStart : null,
                ForecastPeriodEnd = forecastEnd,
            };

            int totalSubscriptions = scopedSubscriptions.Count;
            section.StatusBreakdown = scopedSubscriptions
                .GroupBy(subscription => subscription.Status)
                .OrderByDescending(group => group.Count())
                .ThenBy(group => group.Key.ToString())
                .Select(group => new DonationReportSubscriptionStatusRow
                {
                    StatusKey = group.Key.ToString(),
                    StatusLabel = this.GetSubscriptionStatusLabel(group.Key),
                    Count = group.Count(),
                    SharePercent = totalSubscriptions == 0 ? 0 : (group.Count() * 100.0) / totalSubscriptions,
                })
                .ToList();

            section.FrequencyBreakdown = scopedSubscriptions
                .GroupBy(subscription => this.NormalizeFrequencyLabel(subscription.Frequency))
                .OrderByDescending(group => group.Count())
                .ThenBy(group => group.Key)
                .Select(group =>
                {
                    List<LinkedDonationProjection> paidDonations = group
                        .SelectMany(subscription => subscription.Donations)
                        .Where(donation => donation.PaymentStatus == PaymentStatus.Payed)
                        .ToList();

                    int paidDonationCount = paidDonations.Count;
                    double expectedUpcomingAmount = forecastEnd.HasValue
                        ? group.Sum(subscription => this.ComputeExpectedUpcomingAmount(
                            subscription,
                            forecastStart,
                            forecastEnd.Value))
                        : 0;

                    return new DonationReportSubscriptionFrequencyRow
                    {
                        FrequencyLabel = group.Key,
                        SubscriptionCount = group.Count(),
                        TotalPaidAmount = paidDonations.Sum(donation => donation.DonationAmount),
                        SubscriptionSharePercent = totalSubscriptions == 0
                            ? 0
                            : (group.Count() * 100.0) / totalSubscriptions,
                        AverageDonationAmount = paidDonationCount == 0
                            ? 0
                            : paidDonations.Sum(donation => donation.DonationAmount) / paidDonationCount,
                        ExpectedUpcomingAmount = expectedUpcomingAmount,
                    };
                })
                .ToList();

            section.Subscriptions = scopedSubscriptions
                .Select(subscription =>
                {
                    List<LinkedDonationProjection> paidDonations = subscription.Donations
                        .Where(donation => donation.PaymentStatus == PaymentStatus.Payed)
                        .ToList();

                    return new DonationReportSubscriptionRow
                    {
                        SubscriptionId = subscription.Id,
                        PublicId = subscription.PublicId,
                        StatusKey = subscription.Status.ToString(),
                        StatusLabel = this.GetSubscriptionStatusLabel(subscription.Status),
                        FrequencyKey = this.NormalizeFrequencyLabel(subscription.Frequency),
                        Frequency = string.IsNullOrWhiteSpace(subscription.Frequency)
                            ? "—"
                            : subscription.Frequency,
                        Created = subscription.Created,
                        PaidDonationCount = paidDonations.Count,
                        TotalPaidAmount = paidDonations.Sum(donation => donation.DonationAmount),
                    };
                })
                .OrderByDescending(row => row.TotalPaidAmount)
                .ThenByDescending(row => row.PaidDonationCount)
                .ThenBy(row => row.Created)
                .ToList();

            return section;
        }

        private string GetSubscriptionStatusLabel(SubscriptionStatus status)
        {
            return status switch
            {
                SubscriptionStatus.Created => "Criada",
                SubscriptionStatus.Capture => "Captura",
                SubscriptionStatus.Active => "Ativa",
                SubscriptionStatus.Inactive => "Inativa",
                SubscriptionStatus.Error => "Erro",
                _ => status.ToString(),
            };
        }

        private string NormalizeFrequencyLabel(string frequency)
        {
            if (string.IsNullOrWhiteSpace(frequency))
            {
                return "(sem frequência)";
            }

            return frequency.Trim().TrimStart('_');
        }

        private double ComputeExpectedUpcomingAmount(
            SubscriptionProjection subscription,
            DateTime forecastStart,
            DateTime forecastEnd)
        {
            if (!SubscriptionForecastHelper.IsForecastEligibleStatus(subscription.Status))
            {
                return 0;
            }

            List<LinkedDonationProjection> paidDonations = subscription.Donations
                .Where(donation => donation.PaymentStatus == PaymentStatus.Payed)
                .ToList();
            if (paidDonations.Count == 0)
            {
                return 0;
            }

            double averageDonationAmount = paidDonations.Average(donation => donation.DonationAmount);
            DateTime? lastPaidDonationDate = paidDonations
                .OrderByDescending(donation => donation.DonationDate)
                .Select(donation => (DateTime?)donation.DonationDate)
                .FirstOrDefault();

            int upcomingDonations = SubscriptionForecastHelper.CountUpcomingDonations(
                forecastStart,
                forecastEnd,
                subscription.ExpirationTime,
                lastPaidDonationDate,
                subscription.StartTime,
                subscription.Frequency);

            return upcomingDonations * averageDonationAmount;
        }

        private DateTime? ResolveForecastEnd(
            int? campaignId,
            List<Campaign> campaigns,
            bool useAllItems,
            DateTime generatedAtUtc)
        {
            Campaign? campaign;
            if (useAllItems || !campaignId.HasValue)
            {
                campaign = campaigns.FirstOrDefault(c =>
                    c.Start < generatedAtUtc && c.End > generatedAtUtc && !c.IsDefaultCampaign)
                    ?? campaigns.FirstOrDefault(c => c.IsDefaultCampaign);
            }
            else
            {
                campaign = campaigns.FirstOrDefault(c => c.Id == campaignId.Value);
            }

            return SubscriptionForecastHelper.ResolveForecastPeriodEnd(campaign, generatedAtUtc);
        }

        private DonationReportFilterPayload BuildFilterPayload(
            List<DonationProjection> allDonations,
            List<DonationItemProjection> allItems,
            List<SubscriptionProjection> subscriptionProjections,
            List<Campaign> campaigns,
            DateTime generatedAtUtc)
        {
            var payload = new DonationReportFilterPayload
            {
                All = this.BuildCampaignDetail(
                    null,
                    "Todas as campanhas",
                    allDonations,
                    allItems,
                    subscriptionProjections,
                    campaigns,
                    generatedAtUtc,
                    useAllItems: true),
                Options = new List<DonationReportCampaignFilterOption>
                {
                    new DonationReportCampaignFilterOption
                    {
                        Key = DonationReportFilterPayload.AllCampaignsKey,
                        Label = "Todas as campanhas",
                    },
                },
            };

            payload.All.CampaignKey = DonationReportFilterPayload.AllCampaignsKey;
            payload.All.CampaignName = "Todas as campanhas";

            List<IGrouping<int?, DonationProjection>> campaignGroups = this.OrderCampaignGroups(
                allDonations
                    .GroupBy(d => d.CampaignId)
                    .ToList());

            foreach (IGrouping<int?, DonationProjection> group in campaignGroups)
            {
                string campaignDisplayName = this.ResolveGroupDisplayName(group);
                DonationReportCampaignDetail detail = this.BuildCampaignDetail(
                    group.Key,
                    campaignDisplayName,
                    group.ToList(),
                    allItems,
                    subscriptionProjections,
                    campaigns,
                    generatedAtUtc);
                payload.Campaigns.Add(detail);
                payload.Options.Add(new DonationReportCampaignFilterOption
                {
                    Key = this.BuildCampaignKey(group.Key),
                    Label = campaignDisplayName,
                });
            }

            payload.AllPeriodoOficial = this.BuildCampaignDetail(
                null,
                "Todas as campanhas",
                this.FilterByPeriodoOficial(allDonations, periodoOficial: true),
                allItems,
                subscriptionProjections,
                campaigns,
                generatedAtUtc,
                useAllItems: true);
            payload.AllPeriodoOficial.CampaignKey = DonationReportFilterPayload.AllCampaignsKey;
            payload.AllPeriodoOficial.CampaignName = "Todas as campanhas";

            payload.AllForaPeriodoOficial = this.BuildCampaignDetail(
                null,
                "Todas as campanhas",
                this.FilterByPeriodoOficial(allDonations, periodoOficial: false),
                allItems,
                subscriptionProjections,
                campaigns,
                generatedAtUtc,
                useAllItems: true);
            payload.AllForaPeriodoOficial.CampaignKey = DonationReportFilterPayload.AllCampaignsKey;
            payload.AllForaPeriodoOficial.CampaignName = "Todas as campanhas";

            foreach (IGrouping<int?, DonationProjection> group in campaignGroups)
            {
                string campaignDisplayName = this.ResolveGroupDisplayName(group);
                string campaignKey = this.BuildCampaignKey(group.Key);
                List<DonationProjection> groupDonations = group.ToList();

                DonationReportCampaignDetail periodoOficialDetail = this.BuildCampaignDetail(
                    group.Key,
                    campaignDisplayName,
                    this.FilterByPeriodoOficial(groupDonations, periodoOficial: true),
                    allItems,
                    subscriptionProjections,
                    campaigns,
                    generatedAtUtc);
                periodoOficialDetail.CampaignKey = campaignKey;
                payload.CampaignsPeriodoOficial.Add(periodoOficialDetail);

                DonationReportCampaignDetail foraPeriodoDetail = this.BuildCampaignDetail(
                    group.Key,
                    campaignDisplayName,
                    this.FilterByPeriodoOficial(groupDonations, periodoOficial: false),
                    allItems,
                    subscriptionProjections,
                    campaigns,
                    generatedAtUtc);
                foraPeriodoDetail.CampaignKey = campaignKey;
                payload.CampaignsForaPeriodoOficial.Add(foraPeriodoDetail);
            }

            payload.PeriodoOficialOptions = new List<DonationReportCampaignFilterOption>
            {
                new DonationReportCampaignFilterOption
                {
                    Key = DonationReportFilterPayload.PeriodoOficialAllKey,
                    Label = "Todas as doações",
                },
                new DonationReportCampaignFilterOption
                {
                    Key = DonationReportFilterPayload.PeriodoOficialTrueKey,
                    Label = "Período oficial",
                },
                new DonationReportCampaignFilterOption
                {
                    Key = DonationReportFilterPayload.PeriodoOficialFalseKey,
                    Label = "Fora do período oficial",
                },
            };

            payload.Comparison = this.BuildCampaignComparison(allDonations, allItems, subscriptionProjections);
            payload.ComparisonPeriodoOficial = this.BuildCampaignComparison(
                this.FilterByPeriodoOficial(allDonations, periodoOficial: true),
                allItems,
                subscriptionProjections);
            payload.ComparisonForaPeriodoOficial = this.BuildCampaignComparison(
                this.FilterByPeriodoOficial(allDonations, periodoOficial: false),
                allItems,
                subscriptionProjections);
            return payload;
        }

        private DonationReportCampaignDetail BuildCampaignDetail(
            int? campaignId,
            string campaignDisplayName,
            List<DonationProjection> campaignDonations,
            List<DonationItemProjection> allItems,
            List<SubscriptionProjection> subscriptionProjections,
            List<Campaign> campaigns,
            DateTime generatedAtUtc,
            bool useAllItems = false)
        {
            string campaignKey = campaignId.HasValue || !useAllItems
                ? this.BuildCampaignKey(campaignId)
                : DonationReportFilterPayload.AllCampaignsKey;

            List<DonationItemProjection> campaignItems = this.ResolveCampaignItems(
                campaignDonations,
                allItems,
                campaignId,
                useAllItems);

            double totalPaid = campaignDonations
                .Where(d => d.PaymentStatus == PaymentStatus.Payed)
                .Sum(d => d.DonationAmount);

            int paidCount = campaignDonations.Count(d => d.PaymentStatus == PaymentStatus.Payed);
            int pending = campaignDonations.Count(d =>
                d.PaymentStatus == PaymentStatus.NotPayed || d.PaymentStatus == PaymentStatus.WaitingPayment);
            int total = campaignDonations.Count;
            (_, double medianPaidAmount, _, _) = this.ComputePaidDonationStats(campaignDonations);

            return new DonationReportCampaignDetail
            {
                CampaignKey = campaignKey,
                CampaignName = campaignDisplayName,
                PeriodStart = campaignDonations.Count == 0 ? null : campaignDonations.Min(d => d.DonationDate),
                PeriodEnd = campaignDonations.Count == 0 ? null : campaignDonations.Max(d => d.DonationDate),
                Summary = this.BuildSummary(campaignDonations, campaignItems),
                DailyTrend = this.BuildDailyTrend(campaignDonations),
                FoodBanks = this.BuildFoodBankRows(campaignDonations, campaignItems, totalPaid),
                Products = this.BuildProductRows(campaignItems),
                FoodBankProducts = this.BuildFoodBankProductDetails(campaignItems),
                Payments = this.BuildPaymentRows(campaignDonations),
                PaymentStatuses = this.BuildStatusRows(campaignDonations),
                TemporalAnalysis = this.BuildTemporalAnalysis(campaignDonations),
                PendingCount = pending,
                ConversionPercent = total == 0 ? 0 : (paidCount * 100.0) / total,
                DistinctDonorCount = this.CountDistinctDonors(campaignDonations),
                MedianPaidAmount = medianPaidAmount,
                Donors = useAllItems
                    ? this.BuildDonorsByCampaignAndFoodBank(campaignDonations)
                    : this.BuildDonorsByCampaignAndFoodBank(campaignDonations, campaignId, campaignDisplayName, campaignKey),
                Subscriptions = this.BuildSubscriptionSection(
                    subscriptionProjections,
                    campaignId,
                    useAllItems,
                    generatedAtUtc,
                    this.ResolveForecastEnd(campaignId, campaigns, useAllItems, generatedAtUtc)),
            };
        }

        private DonationReportCampaignComparison BuildCampaignComparison(
            List<DonationProjection> donations,
            List<DonationItemProjection> allItems,
            List<SubscriptionProjection> subscriptionProjections)
        {
            List<IGrouping<int?, DonationProjection>> orderedGroups = this.OrderCampaignGroups(
                donations
                    .GroupBy(d => d.CampaignId)
                    .ToList());

            var comparison = new DonationReportCampaignComparison
            {
                CampaignLabels = orderedGroups.Select(this.ResolveGroupDisplayName).ToList(),
            };

            comparison.CampaignTotals = orderedGroups
                .Select(g => g.Where(d => d.PaymentStatus == PaymentStatus.Payed).Sum(d => d.DonationAmount))
                .ToList();

            comparison.CampaignTotalsPeriodoOficial = orderedGroups
                .Select(g => g.Where(d => d.PaymentStatus == PaymentStatus.Payed && d.PeriodoOficial).Sum(d => d.DonationAmount))
                .ToList();

            comparison.CampaignTotalsForaPeriodoOficial = orderedGroups
                .Select(g => g.Where(d => d.PaymentStatus == PaymentStatus.Payed && !d.PeriodoOficial).Sum(d => d.DonationAmount))
                .ToList();

            comparison.CampaignAverageDonations = new List<double>();
            comparison.CampaignMedianDonations = new List<double>();
            comparison.CampaignMaxDonations = new List<double>();
            comparison.CampaignMinDonations = new List<double>();
            foreach (IGrouping<int?, DonationProjection> group in orderedGroups)
            {
                (double average, double median, double max, double min) = this.ComputePaidDonationStats(group);
                comparison.CampaignAverageDonations.Add(average);
                comparison.CampaignMedianDonations.Add(median);
                comparison.CampaignMaxDonations.Add(max);
                comparison.CampaignMinDonations.Add(min);
            }

            comparison.CampaignSubscriptionCounts = this.BuildCampaignSubscriptionCounts(orderedGroups, subscriptionProjections);
            comparison.SubscriptionCountByStatusSeries = this.BuildSubscriptionCountByStatusSeries(orderedGroups, subscriptionProjections);
            comparison.CampaignDonationCounts = orderedGroups.Select(group => group.Count()).ToList();
            comparison.DonationCountByStatusSeries = this.BuildDonationCountByStatusSeries(orderedGroups);

            Dictionary<string, double[]> bankTotals = new Dictionary<string, double[]>();
            Dictionary<string, double[]> productTotals = new Dictionary<string, double[]>();
            int columnCount = orderedGroups.Count;

            for (int i = 0; i < orderedGroups.Count; i++)
            {
                IGrouping<int?, DonationProjection> group = orderedGroups[i];
                int? campaignId = group.Key;

                foreach (IGrouping<string, DonationProjection> bankGroup in group
                    .Where(d => d.PaymentStatus == PaymentStatus.Payed)
                    .GroupBy(d => d.FoodBankName))
                {
                    if (!bankTotals.TryGetValue(bankGroup.Key, out double[] amounts))
                    {
                        amounts = new double[columnCount];
                        bankTotals[bankGroup.Key] = amounts;
                    }

                    amounts[i] = bankGroup.Sum(d => d.DonationAmount);
                }

                foreach (IGrouping<string, DonationItemProjection> productGroup in allItems
                    .Where(item => item.CampaignId == campaignId && group.Any(donation => donation.Id == item.DonationId))
                    .GroupBy(item => item.ProductName))
                {
                    if (!productTotals.TryGetValue(productGroup.Key, out double[] units))
                    {
                        units = new double[columnCount];
                        productTotals[productGroup.Key] = units;
                    }

                    units[i] = productGroup.Sum(item => item.Quantity);
                }
            }

            comparison.FoodBankAmountSeries = bankTotals
                .Select(kvp => new DonationReportSeriesRow
                {
                    Label = kvp.Key,
                    Values = kvp.Value,
                })
                .OrderByDescending(s => s.Values.Sum())
                .Take(10)
                .ToList();

            comparison.ProductUnitSeries = productTotals
                .Select(kvp => new DonationReportSeriesRow
                {
                    Label = kvp.Key,
                    Values = kvp.Value,
                })
                .OrderByDescending(s => s.Values.Sum())
                .Take(10)
                .ToList();

            return comparison;
        }

        private IList<int> BuildCampaignSubscriptionCounts(
            List<IGrouping<int?, DonationProjection>> orderedGroups,
            List<SubscriptionProjection> subscriptionProjections)
        {
            return orderedGroups
                .Select(group => subscriptionProjections.Count(subscription => this.SubscriptionMatchesCampaign(subscription, group.Key)))
                .ToList();
        }

        private IList<DonationReportSeriesRow> BuildSubscriptionCountByStatusSeries(
            List<IGrouping<int?, DonationProjection>> orderedGroups,
            List<SubscriptionProjection> subscriptionProjections)
        {
            SubscriptionStatus[] statusOrder =
            {
                SubscriptionStatus.Active,
                SubscriptionStatus.Capture,
                SubscriptionStatus.Created,
                SubscriptionStatus.Inactive,
                SubscriptionStatus.Error,
            };

            int columnCount = orderedGroups.Count;
            Dictionary<SubscriptionStatus, int[]> statusCounts = statusOrder.ToDictionary(
                status => status,
                _ => new int[columnCount]);

            for (int columnIndex = 0; columnIndex < orderedGroups.Count; columnIndex++)
            {
                int? campaignId = orderedGroups[columnIndex].Key;
                foreach (IGrouping<SubscriptionStatus, SubscriptionProjection> statusGroup in subscriptionProjections
                    .Where(subscription => this.SubscriptionMatchesCampaign(subscription, campaignId))
                    .GroupBy(subscription => subscription.Status))
                {
                    if (statusCounts.TryGetValue(statusGroup.Key, out int[] counts))
                    {
                        counts[columnIndex] = statusGroup.Count();
                    }
                }
            }

            return statusOrder
                .Select(status => new DonationReportSeriesRow
                {
                    Label = this.GetSubscriptionStatusLabel(status),
                    Values = statusCounts[status].Select(count => (double)count).ToList(),
                })
                .ToList();
        }

        private bool SubscriptionMatchesCampaign(SubscriptionProjection subscription, int? campaignId)
        {
            if (campaignId.HasValue)
            {
                return subscription.InitialDonationCampaignId == campaignId;
            }

            return !subscription.InitialDonationCampaignId.HasValue;
        }

        private IList<DonationReportSeriesRow> BuildDonationCountByStatusSeries(
            List<IGrouping<int?, DonationProjection>> orderedGroups)
        {
            PaymentStatus[] statusOrder =
            {
                PaymentStatus.Payed,
                PaymentStatus.NotPayed,
                PaymentStatus.WaitingPayment,
                PaymentStatus.ErrorPayment,
            };

            int columnCount = orderedGroups.Count;
            Dictionary<PaymentStatus, int[]> statusCounts = statusOrder.ToDictionary(
                status => status,
                _ => new int[columnCount]);

            for (int columnIndex = 0; columnIndex < orderedGroups.Count; columnIndex++)
            {
                foreach (IGrouping<PaymentStatus, DonationProjection> statusGroup in orderedGroups[columnIndex].GroupBy(donation => donation.PaymentStatus))
                {
                    if (statusCounts.TryGetValue(statusGroup.Key, out int[] counts))
                    {
                        counts[columnIndex] = statusGroup.Count();
                    }
                }
            }

            return statusOrder
                .Select(status => new DonationReportSeriesRow
                {
                    Label = this.GetStatusLabel(status),
                    Values = statusCounts[status].Select(count => (double)count).ToList(),
                })
                .ToList();
        }

        private (double Average, double Median, double Max, double Min) ComputePaidDonationStats(
            IEnumerable<DonationProjection> donations)
        {
            List<double> amounts = donations
                .Where(d => d.PaymentStatus == PaymentStatus.Payed)
                .Select(d => d.DonationAmount)
                .OrderBy(amount => amount)
                .ToList();

            if (amounts.Count == 0)
            {
                return (0, 0, 0, 0);
            }

            double average = amounts.Average();
            double min = amounts[0];
            double max = amounts[^1];
            int mid = amounts.Count / 2;
            double median = amounts.Count % 2 == 1
                ? amounts[mid]
                : (amounts[mid - 1] + amounts[mid]) / 2.0;

            return (average, median, max, min);
        }

        private int CountDistinctDonors(IEnumerable<DonationProjection> donations)
        {
            return donations
                .Where(this.IsCountableDonor)
                .Select(d => d.UserId)
                .Distinct()
                .Count();
        }

        private bool IsCountableDonor(DonationProjection donation)
        {
            return donation.PaymentStatus == PaymentStatus.Payed
                && !string.IsNullOrEmpty(donation.UserId)
                && !string.IsNullOrEmpty(donation.UserEmail);
        }

        private IList<DonationReportDonorCampaignFoodBankRow> BuildDonorsByCampaignAndFoodBank(
            List<DonationProjection> donations)
        {
            return this.OrderCampaignGroups(donations.GroupBy(d => d.CampaignId).ToList())
                .Where(group => group.FirstOrDefault()?.IsDefaultCampaign != true)
                .SelectMany(group =>
                {
                    string campaignName = this.ResolveGroupDisplayName(group);
                    string campaignKey = this.BuildCampaignKey(group.Key);
                    return this.BuildDonorsByCampaignAndFoodBank(group.ToList(), group.Key, campaignName, campaignKey);
                })
                .OrderBy(row => row.CampaignName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.FoodBankName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private IList<DonationReportDonorCampaignFoodBankRow> BuildDonorsByCampaignAndFoodBank(
            List<DonationProjection> donations,
            int? campaignId,
            string campaignName,
            string campaignKey)
        {
            if (donations.FirstOrDefault()?.IsDefaultCampaign == true)
            {
                return new List<DonationReportDonorCampaignFoodBankRow>();
            }

            return donations
                .Where(this.IsCountableDonor)
                .GroupBy(d => new { d.FoodBankId, d.FoodBankName })
                .Select(group => new DonationReportDonorCampaignFoodBankRow
                {
                    CampaignKey = campaignKey,
                    CampaignName = campaignName,
                    FoodBankId = group.Key.FoodBankId,
                    FoodBankName = group.Key.FoodBankName,
                    DistinctDonorCount = group.Select(d => d.UserId).Distinct().Count(),
                })
                .OrderByDescending(row => row.DistinctDonorCount)
                .ThenBy(row => row.FoodBankName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private DonationProjection MapDonation(Donation d)
        {
            return new DonationProjection
            {
                Id = d.Id,
                DonationAmount = d.DonationAmount,
                DonationDate = d.DonationDate,
                PaymentStatus = d.PaymentStatus,
                CampaignId = d.CampaignId,
                CampaignName = this.ResolveCampaignDisplayName(d),
                CampaignStart = d.Campaign?.Start,
                IsDefaultCampaign = d.Campaign?.IsDefaultCampaign ?? false,
                IsCashDonation = d.IsCashDonation,
                FoodBankId = d.FoodBank?.Id ?? 0,
                FoodBankName = d.FoodBank?.Name ?? "(não atribuído)",
                ConfirmedPayment = d.ConfirmedPayment,
                PeriodoOficial = DonationPeriodoOficial.IsWithinOfficialPeriod(d.DonationDate, d.Campaign),
                UserId = d.User?.Id,
                UserEmail = d.User?.Email,
            };
        }

        private List<DonationProjection> FilterByPeriodoOficial(
            List<DonationProjection> donations,
            bool periodoOficial)
        {
            return donations.Where(d => d.PeriodoOficial == periodoOficial).ToList();
        }

        private List<DonationItemProjection> ResolveCampaignItems(
            List<DonationProjection> campaignDonations,
            List<DonationItemProjection> allItems,
            int? campaignId,
            bool useAllItems)
        {
            HashSet<int> donationIds = campaignDonations.Select(d => d.Id).ToHashSet();
            IEnumerable<DonationItemProjection> query = allItems.Where(i => donationIds.Contains(i.DonationId));
            if (!useAllItems)
            {
                query = query.Where(i => i.CampaignId == campaignId);
            }

            return query.ToList();
        }

        private DonationReportSummary BuildSummary(
            List<DonationProjection> donations,
            List<DonationItemProjection> items)
        {
            var paid = donations.Where(d => d.PaymentStatus == PaymentStatus.Payed).ToList();
            int pending = donations.Count(d =>
                d.PaymentStatus == PaymentStatus.NotPayed || d.PaymentStatus == PaymentStatus.WaitingPayment);
            int failed = donations.Count(d => d.PaymentStatus == PaymentStatus.ErrorPayment);
            int totalInitiated = donations.Count;
            double totalPaid = paid.Sum(d => d.DonationAmount);
            long totalUnits = items.Sum(i => (long)i.Quantity);
            double totalProductValue = items.Sum(i => i.LineValue);
            int cashCount = paid.Count(d => d.IsCashDonation);
            int foodBankCount = paid.Where(d => d.FoodBankId > 0).Select(d => d.FoodBankId).Distinct().Count();

            return new DonationReportSummary
            {
                TotalPaidAmount = totalPaid,
                PaidDonationCount = paid.Count,
                PendingDonationCount = pending,
                FailedDonationCount = failed,
                AveragePaidAmount = paid.Count == 0 ? 0 : totalPaid / paid.Count,
                MaxSingleDonation = paid.Count == 0 ? 0 : paid.Max(d => d.DonationAmount),
                TotalProductUnits = totalUnits,
                TotalProductValue = totalProductValue,
                CashDonationSharePercent = paid.Count == 0 ? 0 : (cashCount * 100.0) / paid.Count,
                PaymentConversionPercent = totalInitiated == 0 ? 0 : (paid.Count * 100.0) / totalInitiated,
                ActiveFoodBankCount = foodBankCount,
            };
        }

        private IList<DonationReportDailyPoint> BuildDailyTrend(List<DonationProjection> donations)
        {
            return donations
                .Where(d => d.PaymentStatus == PaymentStatus.Payed)
                .GroupBy(d => d.DonationDate.Date)
                .OrderBy(g => g.Key)
                .Select(g => new DonationReportDailyPoint
                {
                    Date = g.Key,
                    PaidAmount = g.Sum(d => d.DonationAmount),
                    PaidCount = g.Count(),
                })
                .ToList();
        }

        private IList<DonationReportOfficialPeriodDailySeries> BuildOfficialPeriodDailyEvolution(
            List<DonationProjection> donations,
            List<Campaign> campaigns)
        {
            Dictionary<int, List<DonationProjection>> paidOfficialDonations = donations
                .Where(donation => donation.PaymentStatus == PaymentStatus.Payed
                    && donation.PeriodoOficial
                    && donation.CampaignId.HasValue)
                .GroupBy(donation => donation.CampaignId.Value)
                .ToDictionary(group => group.Key, group => group.ToList());

            return campaigns
                .Where(campaign => !campaign.IsDefaultCampaign && campaign.ReportEnd.Date >= campaign.Start.Date)
                .OrderBy(campaign => campaign.Start)
                .ThenBy(campaign => campaign.Number, StringComparer.OrdinalIgnoreCase)
                .Select(campaign =>
                {
                    int officialDayCount = (campaign.ReportEnd.Date - campaign.Start.Date).Days + 1;
                    paidOfficialDonations.TryGetValue(campaign.Id, out List<DonationProjection> campaignDonations);
                    campaignDonations ??= new List<DonationProjection>();

                    Dictionary<int, List<DonationProjection>> donationsByOfficialDay = campaignDonations
                        .Select(donation => new
                        {
                            Donation = donation,
                            LocalDate = donation.DonationDate.Kind == DateTimeKind.Utc
                                ? donation.DonationDate.ToLocalTime().Date
                                : donation.DonationDate.Date,
                        })
                        .Select(item => new
                        {
                            item.Donation,
                            Day = (item.LocalDate - campaign.Start.Date).Days + 1,
                        })
                        .Where(item => item.Day >= 1 && item.Day <= officialDayCount)
                        .GroupBy(item => item.Day)
                        .ToDictionary(group => group.Key, group => group.Select(item => item.Donation).ToList());

                    return new DonationReportOfficialPeriodDailySeries
                    {
                        CampaignLabel = campaign.Number,
                        OfficialDayCount = officialDayCount,
                        DonationCounts = Enumerable.Range(1, officialDayCount)
                            .Select(day => donationsByOfficialDay.TryGetValue(day, out List<DonationProjection> dayDonations)
                                ? dayDonations.Count
                                : 0)
                            .ToList(),
                        DonationAmounts = Enumerable.Range(1, officialDayCount)
                            .Select(day => donationsByOfficialDay.TryGetValue(day, out List<DonationProjection> dayDonations)
                                ? dayDonations.Sum(donation => donation.DonationAmount)
                                : 0d)
                            .ToList(),
                    };
                })
                .ToList();
        }

        private IList<DonationReportCampaignRow> BuildCampaignRows(List<DonationProjection> donations)
        {
            return this.OrderCampaignGroups(donations.GroupBy(d => d.CampaignId).ToList())
                .Select(g =>
                {
                    int paidCount = g.Count(d => d.PaymentStatus == PaymentStatus.Payed);
                    int pending = g.Count(d =>
                        d.PaymentStatus == PaymentStatus.NotPayed || d.PaymentStatus == PaymentStatus.WaitingPayment);
                    double paidAmount = g.Where(d => d.PaymentStatus == PaymentStatus.Payed).Sum(d => d.DonationAmount);
                    int total = g.Count();
                    (_, double medianPaidAmount, _, _) = this.ComputePaidDonationStats(g);
                    return new DonationReportCampaignRow
                    {
                        CampaignName = this.ResolveGroupDisplayName(g),
                        PaidAmount = paidAmount,
                        PaidCount = paidCount,
                        PendingCount = pending,
                        AveragePaidAmount = paidCount == 0 ? 0 : paidAmount / paidCount,
                        ConversionPercent = total == 0 ? 0 : (paidCount * 100.0) / total,
                        DistinctDonorCount = this.CountDistinctDonors(g),
                        MedianPaidAmount = medianPaidAmount,
                    };
                })
                .ToList();
        }

        private IList<DonationReportFoodBankRow> BuildFoodBankRows(
            List<DonationProjection> donations,
            List<DonationItemProjection> items,
            double totalPaidAmount)
        {
            var paidByBank = donations
                .Where(d => d.PaymentStatus == PaymentStatus.Payed)
                .GroupBy(d => new { d.FoodBankId, d.FoodBankName })
                .ToDictionary(
                    g => g.Key.FoodBankName,
                    g => new { g.Key.FoodBankId, PaidAmount = g.Sum(d => d.DonationAmount), PaidCount = g.Count() });

            var unitsByBank = items
                .GroupBy(i => i.FoodBankName)
                .ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantity));

            return paidByBank
                .Select(kvp =>
                {
                    unitsByBank.TryGetValue(kvp.Key, out long units);
                    return new DonationReportFoodBankRow
                    {
                        FoodBankId = kvp.Value.FoodBankId,
                        FoodBankName = kvp.Key,
                        PaidAmount = kvp.Value.PaidAmount,
                        PaidCount = kvp.Value.PaidCount,
                        ProductUnits = units,
                        SharePercent = totalPaidAmount == 0 ? 0 : (kvp.Value.PaidAmount * 100.0) / totalPaidAmount,
                    };
                })
                .OrderByDescending(r => r.PaidAmount)
                .ToList();
        }

        private IList<DonationReportProductRow> BuildProductRows(List<DonationItemProjection> items)
        {
            long totalUnits = items.Sum(i => (long)i.Quantity);
            return items
                .GroupBy(i => new { i.ProductName, i.UnitOfMeasure })
                .Select(g => new DonationReportProductRow
                {
                    ProductName = g.Key.ProductName,
                    UnitOfMeasure = g.Key.UnitOfMeasure,
                    Quantity = g.Sum(i => (long)i.Quantity),
                    Value = g.Sum(i => i.LineValue),
                    SharePercent = totalUnits == 0 ? 0 : (g.Sum(i => (long)i.Quantity) * 100.0) / totalUnits,
                })
                .OrderByDescending(r => r.Quantity)
                .ToList();
        }

        private IList<DonationReportFoodBankProductDetail> BuildFoodBankProductDetails(List<DonationItemProjection> items)
        {
            return items
                .GroupBy(item => new { item.FoodBankId, item.FoodBankName })
                .Select(group => new DonationReportFoodBankProductDetail
                {
                    FoodBankId = group.Key.FoodBankId,
                    FoodBankName = group.Key.FoodBankName,
                    Products = this.BuildProductRows(group.ToList()),
                })
                .OrderBy(detail => detail.FoodBankId == 0 ? 1 : 0)
                .ThenBy(detail => detail.FoodBankName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private IList<DonationReportPaymentRow> BuildPaymentRows(List<DonationProjection> donations)
        {
            var paid = donations.Where(d => d.PaymentStatus == PaymentStatus.Payed).ToList();
            double totalPaid = paid.Sum(d => d.DonationAmount);

            return paid
                .GroupBy(d => this.ResolvePaymentLabel(d))
                .Select(g =>
                {
                    double amount = g.Sum(d => d.DonationAmount);
                    return new DonationReportPaymentRow
                    {
                        PaymentTypeKey = g.Key.Key,
                        PaymentTypeLabel = g.Key.Label,
                        PaidAmount = amount,
                        PaidCount = g.Count(),
                        AveragePaidAmount = g.Count() == 0 ? 0 : amount / g.Count(),
                        MaxPaidAmount = g.Max(d => d.DonationAmount),
                        SharePercent = totalPaid == 0 ? 0 : (amount * 100.0) / totalPaid,
                    };
                })
                .OrderByDescending(r => r.PaidAmount)
                .ToList();
        }

        private IList<DonationReportStatusRow> BuildStatusRows(List<DonationProjection> donations)
        {
            int total = donations.Count;
            return donations
                .GroupBy(d => d.PaymentStatus)
                .Select(g => new DonationReportStatusRow
                {
                    StatusLabel = this.GetStatusLabel(g.Key),
                    Count = g.Count(),
                    SharePercent = total == 0 ? 0 : (g.Count() * 100.0) / total,
                })
                .OrderByDescending(r => r.Count)
                .ToList();
        }

        private IList<DonationReportCrossRow> BuildFoodBankProductCross(List<DonationItemProjection> items)
        {
            return items
                .GroupBy(i => new { i.FoodBankName, i.ProductName })
                .Select(g => new DonationReportCrossRow
                {
                    DimensionA = g.Key.FoodBankName,
                    DimensionB = g.Key.ProductName,
                    Amount = g.Sum(i => i.LineValue),
                    Count = g.Sum(i => (long)i.Quantity),
                })
                .OrderByDescending(r => r.Count)
                .Take(40)
                .ToList();
        }

        private IList<DonationReportCrossRow> BuildCampaignPaymentCross(List<DonationProjection> donations)
        {
            return donations
                .Where(d => d.PaymentStatus == PaymentStatus.Payed)
                .GroupBy(d => new { d.CampaignId, Payment = this.ResolvePaymentLabel(d) })
                .Select(g => new DonationReportCrossRow
                {
                    DimensionA = g.Select(d => d.CampaignName).First(),
                    DimensionB = g.Key.Payment.Label,
                    Amount = g.Sum(d => d.DonationAmount),
                    Count = g.Count(),
                })
                .OrderByDescending(r => r.Amount)
                .ToList();
        }

        private IList<DonationReportCrossRow> BuildFoodBankPaymentCross(List<DonationProjection> donations)
        {
            return donations
                .Where(d => d.PaymentStatus == PaymentStatus.Payed)
                .GroupBy(d => new { d.FoodBankName, Payment = this.ResolvePaymentLabel(d) })
                .Select(g => new DonationReportCrossRow
                {
                    DimensionA = g.Key.FoodBankName,
                    DimensionB = g.Key.Payment.Label,
                    Amount = g.Sum(d => d.DonationAmount),
                    Count = g.Count(),
                })
                .OrderByDescending(r => r.Amount)
                .ToList();
        }

        private DonationReportTemporalAnalysis BuildTemporalAnalysis(List<DonationProjection> donations)
        {
            List<DonationProjection> paid = donations
                .Where(d => d.PaymentStatus == PaymentStatus.Payed)
                .ToList();

            var analysis = new DonationReportTemporalAnalysis();
            Dictionary<int, List<DonationProjection>> byHour = paid
                .GroupBy(d => d.DonationDate.Hour)
                .ToDictionary(g => g.Key, g => g.ToList());

            for (int hour = 0; hour < 24; hour++)
            {
                byHour.TryGetValue(hour, out List<DonationProjection> hourDonations);
                hourDonations ??= new List<DonationProjection>();
                analysis.HourlyDistribution.Add(new DonationReportHourlyPoint
                {
                    Hour = hour,
                    HourLabel = hour.ToString("00", PtCulture) + "h",
                    PaidCount = hourDonations.Count,
                    PaidAmount = hourDonations.Sum(d => d.DonationAmount),
                });
            }

            DonationReportHourlyPoint peakHour = analysis.HourlyDistribution
                .OrderByDescending(h => h.PaidCount)
                .ThenByDescending(h => h.PaidAmount)
                .FirstOrDefault();
            if (peakHour != null)
            {
                analysis.PeakHour = peakHour.Hour;
                analysis.PeakHourLabel = peakHour.HourLabel;
                analysis.PeakHourCount = peakHour.PaidCount;
            }

            foreach (DayOfWeek day in WeekdayOrder)
            {
                List<DonationProjection> dayDonations = paid
                    .Where(d => d.DonationDate.DayOfWeek == day)
                    .ToList();
                analysis.WeekdayDistribution.Add(new DonationReportWeekdayPoint
                {
                    DayOfWeek = day,
                    DayLabel = PtCulture.DateTimeFormat.GetDayName(day),
                    PaidCount = dayDonations.Count,
                    PaidAmount = dayDonations.Sum(d => d.DonationAmount),
                });
            }

            DonationReportWeekdayPoint peakDay = analysis.WeekdayDistribution
                .OrderByDescending(d => d.PaidCount)
                .ThenByDescending(d => d.PaidAmount)
                .FirstOrDefault();
            if (peakDay != null)
            {
                analysis.PeakDayOfWeek = peakDay.DayOfWeek;
                analysis.PeakDayLabel = peakDay.DayLabel;
                analysis.PeakDayCount = peakDay.PaidCount;
            }

            return analysis;
        }

        private (string Key, string Label) ResolvePaymentLabel(DonationProjection donation)
        {
            if (donation.IsCashDonation)
            {
                return ("cash", "Numerário");
            }

            PaymentType type = this.donationRepository.GetPaymentType(donation.ConfirmedPayment);
            string label = this.donationRepository.GetPaymentHumanName(donation.ConfirmedPayment);
            if (type == PaymentType.None)
            {
                return ("unknown", string.IsNullOrWhiteSpace(label) || label == "desconhecido" ? "Outro" : label);
            }

            return (type.ToString(), label);
        }

        private string GetStatusLabel(PaymentStatus status)
        {
            return status switch
            {
                PaymentStatus.Payed => "Pago",
                PaymentStatus.NotPayed => "Não pago",
                PaymentStatus.WaitingPayment => "A aguardar pagamento",
                PaymentStatus.ErrorPayment => "Erro de pagamento",
                _ => status.ToString(),
            };
        }

        private DateTime ResolveReportEnd(Campaign campaign)
        {
            if (campaign == null)
            {
                return DateTime.UtcNow;
            }

            if (campaign.ReportEnd > campaign.End)
            {
                return campaign.ReportEnd;
            }

            return campaign.End > DateTime.UtcNow ? DateTime.UtcNow : campaign.End;
        }

        private void AssociateNullCampaignsWithDefault(
            List<DonationProjection> donations,
            List<DonationItemProjection> items,
            List<SubscriptionProjection> subscriptions,
            Campaign defaultCampaign)
        {
            if (defaultCampaign == null)
            {
                return;
            }

            foreach (DonationProjection donation in donations.Where(d => !d.CampaignId.HasValue))
            {
                donation.CampaignId = defaultCampaign.Id;
                donation.CampaignName = defaultCampaign.Number;
                donation.CampaignStart = defaultCampaign.Start;
                donation.IsDefaultCampaign = true;
            }

            foreach (DonationItemProjection item in items.Where(i => !i.CampaignId.HasValue))
            {
                item.CampaignId = defaultCampaign.Id;
                item.CampaignName = defaultCampaign.Number;
            }

            foreach (SubscriptionProjection subscription in subscriptions)
            {
                if (!subscription.InitialDonationCampaignId.HasValue)
                {
                    subscription.InitialDonationCampaignId = defaultCampaign.Id;
                }

                foreach (LinkedDonationProjection donation in subscription.Donations.Where(d => !d.CampaignId.HasValue))
                {
                    donation.CampaignId = defaultCampaign.Id;
                }
            }
        }

        private string BuildCampaignKey(int? campaignId)
        {
            return campaignId.HasValue
                ? campaignId.Value.ToString(PtCulture)
                : DonationReportFilterPayload.NoCampaignKey;
        }

        private async Task EnrichUserLoginsAsync(
            DonationReportSnapshot snapshot,
            CancellationToken cancellationToken)
        {
            if (snapshot.Filters == null)
            {
                return;
            }

            var userLoginRepository = new UserLoginReportRepository(this.dbContext);

            snapshot.Filters.All.UserLogins = await this.SafeGetUserLoginsAsync(
                userLoginRepository,
                campaignId: null,
                cancellationToken);

            foreach (DonationReportCampaignDetail detail in snapshot.Filters.Campaigns)
            {
                if (detail.CampaignKey == DonationReportFilterPayload.NoCampaignKey)
                {
                    detail.UserLogins = this.CreateEmptyUserLoginsSection();
                    continue;
                }

                int? campaignId = this.TryParseCampaignId(detail.CampaignKey);
                if (!campaignId.HasValue && detail.CampaignKey != DonationReportFilterPayload.AllCampaignsKey)
                {
                    detail.UserLogins = this.CreateEmptyUserLoginsSection();
                    continue;
                }

                detail.UserLogins = await this.SafeGetUserLoginsAsync(
                    userLoginRepository,
                    campaignId,
                    cancellationToken);
            }
        }

        private async Task<DonationReportUserLoginSection> SafeGetUserLoginsAsync(
            UserLoginReportRepository userLoginRepository,
            int? campaignId,
            CancellationToken cancellationToken)
        {
            try
            {
                UserLoginReportSnapshot snapshot = await userLoginRepository.GetSnapshotAsync(
                    campaignId,
                    cancellationToken);
                return this.MapUserLogins(snapshot);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                return this.CreateEmptyUserLoginsSection();
            }
        }

        private DonationReportUserLoginSection MapUserLogins(UserLoginReportSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return this.CreateEmptyUserLoginsSection();
            }

            return new DonationReportUserLoginSection
            {
                TotalLogins = snapshot.TotalLogins,
                TotalRegisteredUsers = snapshot.TotalRegisteredUsers,
                Providers = snapshot.Providers
                    .Select(row => new DonationReportUserLoginProviderRow
                    {
                        ProviderKey = row.ProviderKey,
                        ProviderDisplayName = row.ProviderDisplayName,
                        LoginCount = row.LoginCount,
                        RegisteredUserCount = row.RegisteredUserCount,
                    })
                    .ToList(),
            };
        }

        private DonationReportUserLoginSection CreateEmptyUserLoginsSection()
        {
            return new DonationReportUserLoginSection
            {
                TotalLogins = 0,
                TotalRegisteredUsers = 0,
                Providers = new List<DonationReportUserLoginProviderRow>(),
            };
        }

        private int? TryParseCampaignId(string campaignKey)
        {
            if (campaignKey == DonationReportFilterPayload.AllCampaignsKey)
            {
                return null;
            }

            if (int.TryParse(campaignKey, System.Globalization.NumberStyles.Integer, PtCulture, out int campaignId))
            {
                return campaignId;
            }

            return null;
        }

        private string ResolveCampaignDisplayName(Donation donation)
        {
            if (donation.Campaign != null)
            {
                return donation.Campaign.Number;
            }

            if (!string.IsNullOrWhiteSpace(donation.CampaignName))
            {
                return donation.CampaignName;
            }

            return "(sem campanha)";
        }

        private string ResolveGroupDisplayName(IEnumerable<DonationProjection> donations)
        {
            DonationProjection sample = donations.FirstOrDefault();
            if (sample == null)
            {
                return "(sem campanha)";
            }

            return sample.CampaignName ?? "(sem campanha)";
        }

        private List<IGrouping<int?, DonationProjection>> OrderCampaignGroups(
            List<IGrouping<int?, DonationProjection>> campaignGroups)
        {
            return campaignGroups
                .OrderBy(this.GetCampaignSortRank)
                .ThenByDescending(this.GetCampaignSortStart)
                .ThenBy(g => this.ResolveGroupDisplayName(g), StringComparer.Ordinal)
                .ToList();
        }

        private int GetCampaignSortRank(IGrouping<int?, DonationProjection> group)
        {
            if (group.FirstOrDefault()?.IsDefaultCampaign == true)
            {
                return 2;
            }

            return group.Key.HasValue ? 0 : 1;
        }

        private DateTime GetCampaignSortStart(IGrouping<int?, DonationProjection> group)
        {
            return group.FirstOrDefault()?.CampaignStart ?? DateTime.MaxValue;
        }

        private sealed class DonationProjection
        {
            public int Id { get; set; }

            public double DonationAmount { get; set; }

            public DateTime DonationDate { get; set; }

            public PaymentStatus PaymentStatus { get; set; }

            public int? CampaignId { get; set; }

            public string CampaignName { get; set; }

            public DateTime? CampaignStart { get; set; }

            public bool IsDefaultCampaign { get; set; }

            public bool IsCashDonation { get; set; }

            public bool PeriodoOficial { get; set; }

            public int FoodBankId { get; set; }

            public string FoodBankName { get; set; }

            public BasePayment ConfirmedPayment { get; set; }

            public string UserId { get; set; }

            public string UserEmail { get; set; }
        }

        private sealed class DonationItemProjection
        {
            public int DonationId { get; set; }

            public int? CampaignId { get; set; }

            public string CampaignName { get; set; }

            public int FoodBankId { get; set; }

            public string FoodBankName { get; set; }

            public string ProductName { get; set; }

            public string UnitOfMeasure { get; set; }

            public int Quantity { get; set; }

            public double LineValue { get; set; }
        }

        private sealed class SubscriptionProjection
        {
            public int Id { get; set; }

            public Guid PublicId { get; set; }

            public SubscriptionStatus Status { get; set; }

            public string Frequency { get; set; }

            public DateTime Created { get; set; }

            public DateTime StartTime { get; set; }

            public DateTime ExpirationTime { get; set; }

            public int? InitialDonationCampaignId { get; set; }

            public List<LinkedDonationProjection> Donations { get; set; } = new List<LinkedDonationProjection>();
        }

        private sealed class LinkedDonationProjection
        {
            public int DonationId { get; set; }

            public int? CampaignId { get; set; }

            public PaymentStatus PaymentStatus { get; set; }

            public double DonationAmount { get; set; }

            public DateTime DonationDate { get; set; }
        }
    }
}
