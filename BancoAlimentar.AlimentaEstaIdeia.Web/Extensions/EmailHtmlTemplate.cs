// -----------------------------------------------------------------------
// <copyright file="EmailHtmlTemplate.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Extensions
{
    using System;
    using System.Net;
    using System.Text.RegularExpressions;

    /// <summary>
    /// Applies the tenant-managed HTML shell shared by application emails.
    /// </summary>
    public static class EmailHtmlTemplate
    {
        /// <summary>Tenant configuration key for the email HTML template.</summary>
        public const string ConfigurationKey = "Email.HtmlTemplate";

        /// <summary>Placeholder resolved to the current application's base URL when sending email.</summary>
        public const string BaseUrlPlaceholder = "{baseUrl}";

        /// <summary>Default responsive email shell, styled to match the Alimenta Esta Ideia site.</summary>
        public const string DefaultTemplate = "<!doctype html><html lang=\"pt\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>Banco Alimentar</title></head><body style=\"margin:0;background:#f4f6f2;font-family:Arial,Helvetica,sans-serif;color:#26332b\"><table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"background:#f4f6f2;padding:32px 12px\"><tr><td align=\"center\"><table role=\"presentation\" width=\"600\" cellspacing=\"0\" cellpadding=\"0\" style=\"max-width:600px;width:100%;background:#fff;border-radius:8px;overflow:hidden\"><tr><td style=\"background:#005ea8;padding:22px 28px\"><img src=\"{baseUrl}/img/saco-banco-alimentar.png\" alt=\"Banco Alimentar\" width=\"120\" style=\"display:block;max-width:100%;height:auto\"></td></tr><tr><td style=\"padding:32px 28px;line-height:1.6;font-size:16px\">{content}</td></tr><tr><td style=\"padding:18px 28px;background:#edf2eb;color:#526257;font-size:13px\">Federação Portuguesa dos Bancos Alimentares Contra a Fome · <a href=\"https://www.alimentestaideia.pt\" style=\"color:#005ea8\">alimentestaideia.pt</a></td></tr></table></td></tr></table></body></html>";

        private const string PreviousLogoUrl = "https://www.alimentestaideia.pt/images/ba_logo.png";
        private const string PreviousBrandColor = "#2f6b3b";
        private const string BrandColor = "#005ea8";
        private const string LocalImageUrl = "https://localhost:5051/img/saco-banco-alimentar.png";
        private const string DynamicImageUrl = "{baseUrl}/img/saco-banco-alimentar.png";

        /// <summary>
        /// Wraps an HTML fragment or the body of an existing HTML document in the selected template.
        /// </summary>
        /// <param name="body">Email content.</param>
        /// <param name="template">Configured HTML template, or null to use the default.</param>
        /// <param name="baseUrl">Base URL of the current application request or configured public URL.</param>
        /// <returns>The complete email HTML.</returns>
        public static string Apply(string body, string template, string? baseUrl = null)
        {
            string content = Regex.Match(body ?? string.Empty, "<body\\b[^>]*>(.*?)</body\\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline) is { Success: true } match
                ? match.Groups[1].Value
                : body ?? string.Empty;
            content = Regex.Replace(content, "<img\\b[^>]*>", string.Empty, RegexOptions.IgnoreCase);
            string selectedTemplate = string.IsNullOrWhiteSpace(template) || !template.Contains("{content}", StringComparison.Ordinal)
                ? DefaultTemplate
                : template;
            selectedTemplate = NormalizeBranding(selectedTemplate);
            if (TryGetAbsoluteBaseUrl(baseUrl, out string safeBaseUrl))
            {
                selectedTemplate = selectedTemplate.Replace(BaseUrlPlaceholder, safeBaseUrl, StringComparison.Ordinal);
            }
            else
            {
                selectedTemplate = Regex.Replace(
                    selectedTemplate,
                    "<img\\b[^>]*src=[\\\"']\\{baseUrl\\}[^\\\"']*[\\\"'][^>]*>",
                    string.Empty,
                    RegexOptions.IgnoreCase);
            }

            return selectedTemplate.Replace("{content}", NormalizeBranding(content), StringComparison.Ordinal);
        }

        /// <summary>
        /// Updates the previous site logo and green accent in saved templates and legacy email bodies.
        /// </summary>
        /// <param name="html">Email markup.</param>
        /// <returns>Markup with the current logo and site blue accent.</returns>
        public static string NormalizeBranding(string html)
        {
            string brandedHtml = html
                .Replace(PreviousBrandColor, BrandColor, StringComparison.OrdinalIgnoreCase)
                .Replace(LocalImageUrl, DynamicImageUrl, StringComparison.OrdinalIgnoreCase);
            return Regex.Replace(
                brandedHtml,
                "<img\\b[^>]*>",
                match =>
                {
                    return match.Value.Contains(PreviousLogoUrl, StringComparison.OrdinalIgnoreCase)
                        ? $"<img src=\"{DynamicImageUrl}\" alt=\"Banco Alimentar\" width=\"120\" style=\"display:block;max-width:100%;height:auto\">"
                        : match.Value;
                },
                RegexOptions.IgnoreCase);
        }

        private static bool TryGetAbsoluteBaseUrl(string? baseUrl, out string safeBaseUrl)
        {
            safeBaseUrl = string.Empty;
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || string.IsNullOrWhiteSpace(uri.Host))
            {
                return false;
            }

            string path = uri.AbsolutePath == "/" ? string.Empty : uri.AbsolutePath.TrimEnd('/');
            safeBaseUrl = WebUtility.HtmlEncode(uri.GetLeftPart(UriPartial.Authority) + path);
            return true;
        }
    }
}
