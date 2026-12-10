// -----------------------------------------------------------------------
// <copyright file="AdminNotificationType.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Model
{
    /// <summary>
    /// Types of notifications shown to administrators.
    /// </summary>
    public enum AdminNotificationType
    {
        /// <summary>A donation has more than one successful payment.</summary>
        DuplicatePayment = 1,

        /// <summary>A request returned an internal server error.</summary>
        InternalServerError = 2,
    }
}
