// -----------------------------------------------------------------------
// <copyright file="DonationReportReferralSection.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.DonationReport
{
    using System.Collections.Generic;

    /// <summary>
    /// Referral campaign analytics for the generated report.
    /// </summary>
    public class DonationReportReferralSection
    {
        /// <summary>
        /// Gets or sets the total number of referrals.
        /// </summary>
        public int ReferralCount { get; set; }

        /// <summary>
        /// Gets or sets the number of active referrals.
        /// </summary>
        public int ActiveReferralCount { get; set; }

        /// <summary>
        /// Gets or sets the number of inactive referrals.
        /// </summary>
        public int InactiveReferralCount { get; set; }

        /// <summary>
        /// Gets or sets the number of donations attributed to referrals.
        /// </summary>
        public int DonationCount { get; set; }

        /// <summary>
        /// Gets or sets the number of paid donations attributed to referrals.
        /// </summary>
        public int PaidDonationCount { get; set; }

        /// <summary>
        /// Gets or sets the number of referral link and QR code opens recorded.
        /// </summary>
        public int TotalLinkOpenCount { get; set; }

        /// <summary>
        /// Gets or sets the amount from paid referral donations.
        /// </summary>
        public double TotalPaidAmount { get; set; }

        /// <summary>
        /// Gets or sets per-referral performance.
        /// </summary>
        public IList<DonationReportReferralRow> Referrals { get; set; } = new List<DonationReportReferralRow>();

        /// <summary>
        /// Gets or sets daily referral link and QR code opens in UTC.
        /// </summary>
        public IList<DonationReportReferralOpenPoint> OpenEvolution { get; set; } = new List<DonationReportReferralOpenPoint>();
    }
}
