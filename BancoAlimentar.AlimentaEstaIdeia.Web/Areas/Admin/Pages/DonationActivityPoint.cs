// -----------------------------------------------------------------------
// <copyright file="DonationActivityPoint.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Admin.Pages
{
    using System;

    /// <summary>
    /// A donation activity chart bucket.
    /// </summary>
    public sealed record DonationActivityPoint(DateTime Start, string Label, int Count);
}
