// -----------------------------------------------------------------------
// <copyright file="IFunctionExecutionReportIdGenerator.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Repository.FunctionExecutionReports
{
    /// <summary>Execution identifier generator seam.</summary>
    public interface IFunctionExecutionReportIdGenerator
    {
        /// <summary>Creates an execution identifier.</summary>
        string CreateId();
    }
}
