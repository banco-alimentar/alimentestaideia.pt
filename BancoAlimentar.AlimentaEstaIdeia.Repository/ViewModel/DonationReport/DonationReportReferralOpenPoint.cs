// -----------------------------------------------------------------------
// <copyright file="DonationReportReferralOpenPoint.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.DonationReport
{
    using System;

    /// <summary>
    /// Referral link and QR code opens recorded on a UTC date.
    /// </summary>
    public class DonationReportReferralOpenPoint
    {
        /// <summary>
        /// Gets or sets the UTC date of the opens.
        /// </summary>
        public DateTime Date { get; set; }

        /// <summary>
        /// Gets or sets the number of opens recorded on this date.
        /// </summary>
        public int Count { get; set; }
    }
}
