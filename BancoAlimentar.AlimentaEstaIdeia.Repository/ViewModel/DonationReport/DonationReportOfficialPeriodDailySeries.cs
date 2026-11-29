// -----------------------------------------------------------------------
// <copyright file="DonationReportOfficialPeriodDailySeries.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.DonationReport
{
    using System.Collections.Generic;

    /// <summary>
    /// Daily completed donation metrics indexed from the first day of a campaign's official period.
    /// </summary>
    public class DonationReportOfficialPeriodDailySeries
    {
        /// <summary>
        /// Gets or sets the campaign display label.
        /// </summary>
        public string CampaignLabel { get; set; }

        /// <summary>
        /// Gets or sets the number of calendar days in the campaign's official period.
        /// </summary>
        public int OfficialDayCount { get; set; }

        /// <summary>
        /// Gets or sets paid donation counts for each official day, starting with day one.
        /// </summary>
        public IList<int> DonationCounts { get; set; } = new List<int>();

        /// <summary>
        /// Gets or sets paid donation amounts for each official day, starting with day one.
        /// </summary>
        public IList<double> DonationAmounts { get; set; } = new List<double>();
    }
}
