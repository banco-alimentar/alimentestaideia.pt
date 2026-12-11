// -----------------------------------------------------------------------
// <copyright file="AdminEmailChallenge.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Identity.Pages.Account
{
    using System;
    using System.Globalization;
    using System.Linq;
    using System.Net.Mail;
    using System.Security.Claims;
    using System.Security.Cryptography;
    using System.Text;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model.Identity;
    using BancoAlimentar.AlimentaEstaIdeia.Web;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Middleware;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using Microsoft.AspNetCore.Authentication;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Identity;
    using Microsoft.AspNetCore.Identity.UI.Services;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.Localization;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.AspNetCore.RateLimiting;
    using Microsoft.Extensions.Logging;

    /// <summary>
    /// Verifies the signed-in user's email before access to the Admin area.
    /// </summary>
    [Authorize]
    [EnableRateLimiting("admin-email-challenge")]
    public class AdminEmailChallengeModel : PageModel
    {
        private const string SessionKey = "AdminEmailChallenge";
        private const int CodeMinimum = 100000;
        private const int CodeMaximum = 1000000;
        private const int CodeLifetimeMinutes = 10;
        private const int MaximumAttempts = 5;
        private const int ResendCooldownSeconds = 60;

        private readonly UserManager<WebUser> userManager;
        private readonly SignInManager<WebUser> signInManager;
        private readonly IEmailSender emailSender;
        private readonly IHtmlLocalizer<IdentitySharedResources> identityLocalizer;
        private readonly IHtmlLocalizer pageLocalizer;
        private readonly ILogger<AdminEmailChallengeModel> logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="AdminEmailChallengeModel"/> class.
        /// </summary>
        /// <param name="userManager">The user manager.</param>
        /// <param name="signInManager">The sign-in manager.</param>
        /// <param name="emailSender">The email sender.</param>
        /// <param name="identityLocalizer">Shared identity resources.</param>
        /// <param name="htmlLocalizerFactory">The HTML localizer factory.</param>
        /// <param name="logger">The logger.</param>
        public AdminEmailChallengeModel(
            UserManager<WebUser> userManager,
            SignInManager<WebUser> signInManager,
            IEmailSender emailSender,
            IHtmlLocalizer<IdentitySharedResources> identityLocalizer,
            IHtmlLocalizerFactory htmlLocalizerFactory,
            ILogger<AdminEmailChallengeModel> logger)
        {
            this.userManager = userManager;
            this.signInManager = signInManager;
            this.emailSender = emailSender;
            this.identityLocalizer = identityLocalizer;
            this.pageLocalizer = htmlLocalizerFactory.Create(
                "BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Identity.Pages.Account.AdminEmailChallenge",
                typeof(AdminEmailChallengeModel).Assembly.GetName().Name);
            this.logger = logger;
        }

        /// <summary>
        /// Gets or sets the one-time code entered by the user.
        /// </summary>
        [BindProperty]
        public string Code { get; set; }

        /// <summary>
        /// Gets or sets the local destination requested by the user.
        /// </summary>
        [BindProperty(SupportsGet = true)]
        public string ReturnUrl { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether a code was sent.
        /// </summary>
        public bool CodeSent { get; set; }

        /// <summary>
        /// Displays the challenge form.
        /// </summary>
        /// <param name="returnUrl">The local destination requested by the user.</param>
        /// <returns>The challenge page or an access-denied redirect.</returns>
        public async Task<IActionResult> OnGetAsync(string returnUrl = null)
        {
            ReturnUrl = this.GetSafeReturnUrl(returnUrl);
            if (!await this.IsEligibleAdminAsync())
            {
                return RedirectToPage("./AccessDenied");
            }

            CodeSent = HttpContext.Session.GetObjectFromJson<ChallengeState>(SessionKey) != null;
            return Page();
        }

        /// <summary>
        /// Sends a one-time code to the signed-in user's confirmed email address.
        /// </summary>
        /// <param name="returnUrl">The local destination requested by the user.</param>
        /// <returns>The challenge page.</returns>
        public async Task<IActionResult> OnPostSendCodeAsync(string returnUrl = null)
        {
            ReturnUrl = this.GetSafeReturnUrl(returnUrl);
            if (!await this.IsEligibleAdminAsync())
            {
                return RedirectToPage("./AccessDenied");
            }

            var user = await userManager.GetUserAsync(User);
            if (user == null || string.IsNullOrWhiteSpace(user.Email) || !await userManager.IsEmailConfirmedAsync(user))
            {
                ModelState.AddModelError(string.Empty, pageLocalizer["AdminEmailCodeUnavailable"].Value);
                return Page();
            }

            DateTime now = DateTime.UtcNow;
            var previousState = HttpContext.Session.GetObjectFromJson<ChallengeState>(SessionKey);
            if (previousState != null
                && string.Equals(previousState.UserId, user.Id, StringComparison.Ordinal)
                && previousState.SentAtUtc > now.AddSeconds(-ResendCooldownSeconds))
            {
                ModelState.AddModelError(string.Empty, pageLocalizer["EmailCodeResendTooSoon"].Value);
                CodeSent = true;
                return Page();
            }

            string code = RandomNumberGenerator.GetInt32(CodeMinimum, CodeMaximum).ToString(CultureInfo.InvariantCulture);
            var state = new ChallengeState
            {
                UserId = user.Id,
                Salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ExpiresAtUtc = now.AddMinutes(CodeLifetimeMinutes),
                SentAtUtc = now,
            };
            state.CodeHash = HashCode(state.Salt, code);
            HttpContext.Session.SaveObjectAsJson(SessionKey, state);

            try
            {
                await emailSender.SendEmailAsync(
                    user.Email,
                    identityLocalizer["AdminEmailCodeSubject"].Value,
                    string.Format(CultureInfo.CurrentCulture, identityLocalizer["AdminEmailCodeBody"].Value, code));
                CodeSent = true;
            }
            catch (SmtpException exception)
            {
                HttpContext.Session.Remove(SessionKey);
                logger.LogError(exception, "Failed to send the Admin email challenge code.");
                ModelState.AddModelError(string.Empty, pageLocalizer["EmailCodeSendFailed"].Value);
            }

            return Page();
        }

        /// <summary>
        /// Verifies the code and issues an eight-hour Admin step-up claim.
        /// </summary>
        /// <param name="returnUrl">The local destination requested by the user.</param>
        /// <returns>The local destination or the challenge page.</returns>
        public async Task<IActionResult> OnPostVerifyCodeAsync(string returnUrl = null)
        {
            ReturnUrl = this.GetSafeReturnUrl(returnUrl);
            if (!await this.IsEligibleAdminAsync())
            {
                return RedirectToPage("./AccessDenied");
            }

            var user = await userManager.GetUserAsync(User);
            var state = HttpContext.Session.GetObjectFromJson<ChallengeState>(SessionKey);
            CodeSent = state != null;
            if (user == null || state == null || !string.Equals(state.UserId, user.Id, StringComparison.Ordinal))
            {
                HttpContext.Session.Remove(SessionKey);
                ModelState.AddModelError(string.Empty, pageLocalizer["EmailCodeExpired"].Value);
                return Page();
            }

            if (state.ExpiresAtUtc < DateTime.UtcNow)
            {
                HttpContext.Session.Remove(SessionKey);
                CodeSent = false;
                ModelState.AddModelError(string.Empty, pageLocalizer["EmailCodeExpired"].Value);
                return Page();
            }

            if (state.Attempts >= MaximumAttempts)
            {
                HttpContext.Session.Remove(SessionKey);
                CodeSent = false;
                ModelState.AddModelError(string.Empty, pageLocalizer["EmailCodeTooManyAttempts"].Value);
                return Page();
            }

            state.Attempts++;
            string enteredCode = Code?.Trim() ?? string.Empty;
            if (!IsCodeValid(state, enteredCode))
            {
                if (state.Attempts >= MaximumAttempts)
                {
                    HttpContext.Session.Remove(SessionKey);
                    CodeSent = false;
                    ModelState.AddModelError(string.Empty, pageLocalizer["EmailCodeTooManyAttempts"].Value);
                }
                else
                {
                    HttpContext.Session.SaveObjectAsJson(SessionKey, state);
                    ModelState.AddModelError(string.Empty, pageLocalizer["EmailCodeInvalid"].Value);
                }

                return Page();
            }

            HttpContext.Session.Remove(SessionKey);
            var authentication = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
            if (!authentication.Succeeded || authentication.Properties == null)
            {
                return RedirectToPage("./Login", new { ReturnUrl });
            }

            Claim verifiedAt = new Claim(
                AdminAuthenticationGateMiddleware.AdminEmailVerifiedAtClaim,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            await signInManager.SignInWithClaimsAsync(user, authentication.Properties, new[] { verifiedAt });
            return LocalRedirect(ReturnUrl);
        }

        private string HashCode(string salt, string code)
        {
            return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(salt, ":", code))));
        }

        private bool IsCodeValid(ChallengeState state, string code)
        {
            if (code.Length != 6 || code.Any(character => character < '0' || character > '9'))
            {
                return false;
            }

            try
            {
                byte[] expected = Convert.FromBase64String(state.CodeHash);
                byte[] actual = Convert.FromBase64String(this.HashCode(state.Salt, code));
                return CryptographicOperations.FixedTimeEquals(expected, actual);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private async Task<bool> IsEligibleAdminAsync()
        {
            var user = await userManager.GetUserAsync(User);
            if (user == null)
            {
                return false;
            }

            var roles = await userManager.GetRolesAsync(user);
            return roles.Contains("Admin", StringComparer.Ordinal)
                || roles.Contains("Manager", StringComparer.Ordinal)
                || roles.Contains("SuperAdmin", StringComparer.Ordinal);
        }

        private string GetSafeReturnUrl(string returnUrl)
        {
            return Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/Admin");
        }

        private sealed class ChallengeState
        {
            public string UserId { get; set; }

            public string Salt { get; set; }

            public string CodeHash { get; set; }

            public DateTime ExpiresAtUtc { get; set; }

            public DateTime SentAtUtc { get; set; }

            public int Attempts { get; set; }
        }
    }
}
