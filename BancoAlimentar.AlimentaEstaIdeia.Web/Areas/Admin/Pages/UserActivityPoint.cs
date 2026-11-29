// -----------------------------------------------------------------------
// <copyright file="UserActivityPoint.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Admin.Pages
{
    /// <summary>
    /// A login or registration activity bucket.
    /// </summary>
    public sealed record UserActivityPoint(string Label, int Count);
}
