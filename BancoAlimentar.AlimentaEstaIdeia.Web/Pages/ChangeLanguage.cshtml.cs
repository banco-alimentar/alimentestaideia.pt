// -----------------------------------------------------------------------
// <copyright file="ChangeLanguage.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Pages
{
    using System;
    using System.Linq;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Localization;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Change language model.
    /// </summary>
    public class ChangeLanguageModel : PageModel
    {
        private readonly RequestLocalizationOptions localizationOptions;

        /// <summary>Initializes a new instance of the <see cref="ChangeLanguageModel"/> class.</summary>
        /// <param name="localizationOptions">Configured supported cultures.</param>
        public ChangeLanguageModel(IOptions<RequestLocalizationOptions> localizationOptions)
        {
            this.localizationOptions = localizationOptions.Value;
        }

        /// <summary>
        /// Execute the post operation.
        /// </summary>
        /// <param name="culture">New culture.</param>
        /// <param name="returnUrl">Return url.</param>
        /// <returns>A redirection.</returns>
        public IActionResult OnPost(string culture = null, string returnUrl = null)
        {
            return ChangeLanguage(culture, returnUrl);
        }

        /// <summary>
        /// Execute the get operation.
        /// </summary>
        /// <param name="culture">New culture.</param>
        /// <param name="returnUrl">Return url.</param>
        /// <returns>A redirection.</returns>
        public IActionResult OnGet(string culture = null, string returnUrl = null)
        {
            return ChangeLanguage(culture, returnUrl);
        }

        private IActionResult ChangeLanguage(string culture, string returnUrl)
        {
            if (!string.IsNullOrEmpty(culture))
            {
                string supportedCulture = this.localizationOptions.SupportedUICultures
                    .FirstOrDefault(item => string.Equals(item.Name, culture, StringComparison.OrdinalIgnoreCase))?.Name;
                if (supportedCulture == null)
                {
                    return this.BadRequest("Unsupported culture.");
                }

                Response.Cookies.Append(
                    CookieRequestCultureProvider.DefaultCookieName,
                    CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(supportedCulture)),
                    new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true });
            }

            if (!string.IsNullOrEmpty(returnUrl) && this.Url.IsLocalUrl(returnUrl))
            {
                return this.LocalRedirect(returnUrl);
            }
            else
            {
                return this.RedirectToPage("./Index");
            }
        }
    }
}
