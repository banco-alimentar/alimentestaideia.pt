// -----------------------------------------------------------------------
// <copyright file="AdminAuthenticationGateMiddleware.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Middleware
{
    using System;
    using System.Globalization;
    using System.Security.Claims;
    using System.Threading.Tasks;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.WebUtilities;

    /// <summary>
    /// Requires an email challenge before users with local credentials enter the Admin area.
    /// </summary>
    public class AdminAuthenticationGateMiddleware
    {
        /// <summary>
        /// Identifies the claim that stores the Admin email verification time.
        /// </summary>
        public const string AdminEmailVerifiedAtClaim = "alimentestaideia:admin-email-verified-at";

        private static readonly TimeSpan EmailChallengeLifetime = TimeSpan.FromHours(8);
        private readonly RequestDelegate next;

        /// <summary>
        /// Initializes a new instance of the <see cref="AdminAuthenticationGateMiddleware"/> class.
        /// </summary>
        /// <param name="next">The next request delegate.</param>
        public AdminAuthenticationGateMiddleware(RequestDelegate next)
        {
            this.next = next;
        }

        /// <summary>
        /// Redirects privileged local-password sessions to the email challenge.
        /// </summary>
        /// <param name="context">The current HTTP context.</param>
        /// <returns>A task that represents the request operation.</returns>
        public async Task InvokeAsync(HttpContext context)
        {
            if (context.Request.Path.StartsWithSegments("/Admin", StringComparison.OrdinalIgnoreCase)
                && context.User.Identity?.IsAuthenticated == true
                && HasAdminRole(context.User)
                && !HasAcceptedAuthenticationMethod(context.User)
                && !HasRecentEmailChallenge(context.User))
            {
                string returnUrl = string.Concat(
                    context.Request.PathBase,
                    context.Request.Path,
                    context.Request.QueryString);
                string challengeUrl = QueryHelpers.AddQueryString(
                    string.Concat(context.Request.PathBase, "/Identity/Account/AdminEmailChallenge"),
                    "returnUrl",
                    returnUrl);
                context.Response.Redirect(challengeUrl);
                return;
            }

            await this.next(context);
        }

        private bool HasAdminRole(ClaimsPrincipal principal)
        {
            return principal.IsInRole("Admin")
                || principal.IsInRole("Manager")
                || principal.IsInRole("SuperAdmin");
        }

        private bool HasAcceptedAuthenticationMethod(ClaimsPrincipal principal)
        {
            string method = principal.FindFirstValue(ClaimTypes.AuthenticationMethod);
            return method == "EmailCode"
                || method == "Google"
                || method == "Facebook"
                || method == "Microsoft"
                || method == "Twitter";
        }

        private bool HasRecentEmailChallenge(ClaimsPrincipal principal)
        {
            string verifiedAt = principal.FindFirstValue(AdminEmailVerifiedAtClaim);
            if (!long.TryParse(verifiedAt, NumberStyles.None, CultureInfo.InvariantCulture, out long unixTimeSeconds))
            {
                return false;
            }

            DateTimeOffset verifiedAtUtc;
            try
            {
                verifiedAtUtc = DateTimeOffset.FromUnixTimeSeconds(unixTimeSeconds);
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }

            TimeSpan age = DateTimeOffset.UtcNow - verifiedAtUtc;
            return age >= TimeSpan.Zero && age < EmailChallengeLifetime;
        }
    }
}
