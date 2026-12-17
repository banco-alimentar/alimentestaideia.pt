// -----------------------------------------------------------------------
// <copyright file="DonationReportSnapshot.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.DonationReport
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Aggregated donation analytics for static report generation.
    /// </summary>
    public class DonationReportSnapshot
    {
        /// <summary>
        /// Gets or sets when the snapshot was built (UTC).
        /// </summary>
        public DateTime GeneratedAtUtc { get; set; }

        /// <summary>
        /// Gets or sets the tenant display name.
        /// </summary>
        public string TenantDisplayName { get; set; }

        /// <summary>
        /// Gets or sets the reporting period start (inclusive).
        /// </summary>
        public DateTime PeriodStart { get; set; }

        /// <summary>
        /// Gets or sets the reporting period end (inclusive).
        /// </summary>
        public DateTime PeriodEnd { get; set; }

        /// <summary>
        /// Gets or sets the active campaign label.
        /// </summary>
        public string CampaignLabel { get; set; }

        /// <summary>
        /// Gets or sets headline KPIs.
        /// </summary>
        public DonationReportSummary Summary { get; set; }

        /// <summary>
        /// Gets or sets daily paid donation trend.
        /// </summary>
        public IList<DonationReportDailyPoint> DailyTrend { get; set; } = new List<DonationReportDailyPoint>();

        /// <summary>
        /// Gets or sets daily donation counts and amounts by official campaign day.
        /// </summary>
        public IList<DonationReportOfficialPeriodDailySeries> OfficialPeriodDailyEvolution { get; set; } =
            new List<DonationReportOfficialPeriodDailySeries>();

        /// <summary>
        /// Gets or sets per-campaign metrics (all campaigns, not only active).
        /// </summary>
        public IList<DonationReportCampaignRow> Campaigns { get; set; } = new List<DonationReportCampaignRow>();

        /// <summary>
        /// Gets or sets per food bank metrics for the active period.
        /// </summary>
        public IList<DonationReportFoodBankRow> FoodBanks { get; set; } = new List<DonationReportFoodBankRow>();

        /// <summary>
        /// Gets or sets per product metrics for the active period.
        /// </summary>
        public IList<DonationReportProductRow> Products { get; set; } = new List<DonationReportProductRow>();

        /// <summary>
        /// Gets or sets per payment type metrics for the active period.
        /// </summary>
        public IList<DonationReportPaymentRow> Payments { get; set; } = new List<DonationReportPaymentRow>();

        /// <summary>
        /// Gets or sets payment status funnel for the active period.
        /// </summary>
        public IList<DonationReportStatusRow> PaymentStatuses { get; set; } = new List<DonationReportStatusRow>();

        /// <summary>
        /// Gets or sets food bank × product cross-tab (top combinations).
        /// </summary>
        public IList<DonationReportCrossRow> FoodBankByProduct { get; set; } = new List<DonationReportCrossRow>();

        /// <summary>
        /// Gets or sets campaign × payment type cross-tab.
        /// </summary>
        public IList<DonationReportCrossRow> CampaignByPayment { get; set; } = new List<DonationReportCrossRow>();

        /// <summary>
        /// Gets or sets food bank × payment type cross-tab.
        /// </summary>
        public IList<DonationReportCrossRow> FoodBankByPayment { get; set; } = new List<DonationReportCrossRow>();

        /// <summary>
        /// Gets or sets client-side filter payload (campaign drill-down and evolution).
        /// </summary>
        public DonationReportFilterPayload Filters { get; set; }

        /// <summary>
        /// Gets or sets time-of-day and day-of-week patterns for the active period.
        /// </summary>
        public DonationReportTemporalAnalysis TemporalAnalysis { get; set; }

        /// <summary>
        /// Gets or sets subscription analytics for all campaigns combined.
        /// </summary>
        public DonationReportSubscriptionSection Subscriptions { get; set; }

        /// <summary>
        /// Gets or sets referral analytics for all referrals in the tenant.
        /// </summary>
        public DonationReportReferralSection Referrals { get; set; } = new DonationReportReferralSection();

        /// <summary>
        /// Gets or sets distinct donor counts per campaign and food bank (all campaigns).
        /// </summary>
        public IList<DonationReportDonorCampaignFoodBankRow> Donors { get; set; } =
            new List<DonationReportDonorCampaignFoodBankRow>();
    }
}
