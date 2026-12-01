// -----------------------------------------------------------------------
// <copyright file="NotFound.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Pages
{
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.RazorPages;

    /// <summary>
    /// Not-found page model.
    /// </summary>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public class NotFoundModel : PageModel
    {
        /// <summary>
        /// Sets the HTTP response to 404 Not Found.
        /// </summary>
        public void OnGet()
        {
            this.Response.StatusCode = StatusCodes.Status404NotFound;
        }
    }
}
