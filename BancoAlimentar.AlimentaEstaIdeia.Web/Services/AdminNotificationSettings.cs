// -----------------------------------------------------------------------
// <copyright file="AdminNotificationSettings.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Services
{
    using System.ComponentModel.DataAnnotations;

    /// <summary>Email settings for admin notifications.</summary>
    public class AdminNotificationSettings
    {
        /// <summary>Gets or sets the recipient address.</summary>
        [StringLength(320)]
        public string EmailAddress { get; set; } = string.Empty;

        /// <summary>Gets or sets a value indicating whether duplicate payment emails are enabled.</summary>
        public bool DuplicatePaymentEmailEnabled { get; set; }

        /// <summary>Gets or sets a value indicating whether internal server error emails are enabled.</summary>
        public bool InternalServerErrorEmailEnabled { get; set; }
    }
}
