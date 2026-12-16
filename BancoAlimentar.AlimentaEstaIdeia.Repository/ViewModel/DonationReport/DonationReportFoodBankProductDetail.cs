// -----------------------------------------------------------------------
// <copyright file="DonationReportFoodBankProductDetail.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.ViewModel.DonationReport
{
    using System.Collections.Generic;

    /// <summary>
    /// Product metrics for one food bank in a campaign and reporting period.
    /// </summary>
    public class DonationReportFoodBankProductDetail
    {
        /// <summary>
        /// Gets or sets the food bank identifier.
        /// </summary>
        public int FoodBankId { get; set; }

        /// <summary>
        /// Gets or sets the food bank name.
        /// </summary>
        public string FoodBankName { get; set; }

        /// <summary>
        /// Gets or sets the product metrics for the food bank.
        /// </summary>
        public IList<DonationReportProductRow> Products { get; set; } = new List<DonationReportProductRow>();
    }
}
