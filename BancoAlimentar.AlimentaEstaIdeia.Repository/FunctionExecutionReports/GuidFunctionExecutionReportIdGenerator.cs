// -----------------------------------------------------------------------
// <copyright file="GuidFunctionExecutionReportIdGenerator.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.FunctionExecutionReports
{
    using System;

    /// <summary>GUID-based production identifier generator.</summary>
    public sealed class GuidFunctionExecutionReportIdGenerator : IFunctionExecutionReportIdGenerator
    {
        /// <inheritdoc />
        public string CreateId() => Guid.NewGuid().ToString("N");
    }
}
