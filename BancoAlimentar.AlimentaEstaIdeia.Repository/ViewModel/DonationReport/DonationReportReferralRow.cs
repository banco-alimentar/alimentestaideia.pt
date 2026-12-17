// -----------------------------------------------------------------------
// <copyright file="DonationReportReferralRow.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.DonationReport
{
    using System;

    /// <summary>
    /// Referral campaign performance metrics.
    /// </summary>
    public class DonationReportReferralRow
    {
        /// <summary>
        /// Gets or sets the referral identifier.
        /// </summary>
        public int ReferralId { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether this referral is active.
        /// </summary>
        public bool Active { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether this referral is public.
        /// </summary>
        public bool IsPublic { get; set; }

        /// <summary>
        /// Gets or sets the referral creation date.
        /// </summary>
        public DateTime CreateDate { get; set; }

        /// <summary>
        /// Gets or sets the number of link and QR code opens recorded for this referral.
        /// </summary>
        public int LinkOpenCount { get; set; }

        /// <summary>
        /// Gets or sets the total number of attributed donations.
        /// </summary>
        public int DonationCount { get; set; }

        /// <summary>
        /// Gets or sets the number of paid attributed donations.
        /// </summary>
        public int PaidDonationCount { get; set; }

        /// <summary>
        /// Gets or sets the amount from paid attributed donations.
        /// </summary>
        public double PaidAmount { get; set; }

        /// <summary>
        /// Gets the average paid donation amount.
        /// </summary>
        public double AveragePaidAmount => this.PaidDonationCount == 0 ? 0 : this.PaidAmount / this.PaidDonationCount;

        /// <summary>
        /// Gets the percentage of recorded opens that resulted in a paid donation.
        /// </summary>
        public double ConversionPercent => this.LinkOpenCount == 0 ? 0 : (this.PaidDonationCount * 100d) / this.LinkOpenCount;
    }
}
