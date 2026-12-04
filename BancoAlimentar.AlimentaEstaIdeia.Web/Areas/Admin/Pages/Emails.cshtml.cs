// -----------------------------------------------------------------------
// <copyright file="Emails.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Admin.Pages
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel.DataAnnotations;
    using System.Linq;
    using System.Net.Mail;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Sas.ConfigurationProvider;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Extensions;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.Logging;

    /// <summary>Lists application emails, sends representative samples, and manages the shared HTML template.</summary>
    public class EmailsModel : PageModel
    {
        private readonly ApplicationDbContext context;
        private readonly IMail mail;
        private readonly IConfiguration configuration;
        private readonly RuntimeCacheInvalidationService invalidation;
        private readonly ILogger<EmailsModel> logger;

        /// <summary>Initializes a new instance of the <see cref="EmailsModel"/> class.</summary>
        public EmailsModel(
            ApplicationDbContext context,
            IMail mail,
            IConfiguration configuration,
            RuntimeCacheInvalidationService invalidation,
            ILogger<EmailsModel> logger)
        {
            this.context = context;
            this.mail = mail;
            this.configuration = configuration;
            this.invalidation = invalidation;
            this.logger = logger;
        }

        /// <summary>Gets the email templates supported by the application.</summary>
        public IReadOnlyList<EmailOption> Emails { get; } = new[]
        {
            new EmailOption("EmailConfirmation", "Email confirmation", "Confirm your email address", "<p>Olá Ana Silva,</p><p>Confirme o seu endereço de email para ativar a sua conta.</p><p><a href=\"https://www.alimentestaideia.pt/Identity/Account/ConfirmEmail?userId=sample&code=sample\">Confirmar endereço de email</a></p>"),
            new EmailOption("PasswordReset", "Password reset", "Reset your password", "<p>Olá Ana Silva,</p><p>Recebemos um pedido para alterar a palavra-passe da sua conta.</p><p><a href=\"https://www.alimentestaideia.pt/Identity/Account/ResetPassword?code=sample\">Alterar palavra-passe</a></p>"),
            new EmailOption("EmailChange", "Email address change", "Confirm your new email address", "<p>Olá Ana Silva,</p><p>Confirme o novo endereço de email da sua conta: ana.silva@example.pt</p><p><a href=\"https://www.alimentestaideia.pt/Identity/Account/ConfirmEmailChange?userId=sample&email=ana.silva%40example.pt&code=sample\">Confirmar novo endereço</a></p>"),
            new EmailOption("LoginCode", "Login verification code", "Your sign-in code", "<p>Olá Ana Silva,</p><p>O seu código de acesso é <strong>123456</strong>.</p>"),
            new EmailOption("ExternalLogin", "External login verification", "Verify your external sign-in", "<p>Olá Ana Silva,</p><p>Use o código <strong>123456</strong> para confirmar o início de sessão através de Microsoft.</p>"),
            new EmailOption("DonationPaidReceipt", "Donation payment confirmation with receipt", "Confirm your donation and receipt", "<p>Olá Ana Silva,</p><p>Confirmamos o pagamento da sua doação de <strong>25,00 €</strong>. Segue em anexo o recibo de donativo.</p><p>Referência de teste: DON-2026-001.</p>"),
            new EmailOption("DonationPaid", "Donation payment confirmation", "Confirm your donation", "<p>Olá Ana Silva,</p><p>Confirmamos o pagamento da sua doação de <strong>25,00 €</strong>. Muito obrigado pelo seu apoio.</p><p>Referência: DON-2026-002.</p>"),
            new EmailOption("SubscriptionPaidReceipt", "Subscription payment confirmation with receipt", "Confirm your regular donation and receipt", "<p>Olá Ana Silva,</p><p>Confirmamos o pagamento da sua doação regular de <strong>10,00 €</strong>. Segue em anexo o recibo.</p><p>Subscrição: SUB-2026-003.</p>"),
            new EmailOption("SubscriptionPaid", "Subscription payment confirmation", "Confirm your regular donation", "<p>Olá Ana Silva,</p><p>Confirmamos o pagamento da sua doação regular de <strong>10,00 €</strong>.</p><p>Subscrição: SUB-2026-004.</p>"),
            new EmailOption("PaymentReference", "Multibanco payment reference", "Payment details for your donation", "<p>Olá Ana Silva,</p><p>Entidade: <strong>12345</strong><br>Referência: <strong>123 456 789</strong><br>Valor: <strong>25,00 €</strong></p><p>Esta referência de teste não deve ser paga.</p>"),
            new EmailOption("PaymentReminder", "Multibanco payment reminder", "Your donation payment is pending", "<p>Olá Ana Silva,</p><p>A sua doação de <strong>25,00 €</strong> aguarda pagamento. Entidade <strong>12345</strong>, referência <strong>123 456 789</strong>.</p><p>Dados fictícios para teste; não efetue qualquer pagamento.</p>"),
            new EmailOption("SubscriptionFailed", "Failed recurring payment", "We could not process your regular donation", "<p>Olá Ana Silva,</p><p>Não foi possível processar o pagamento de <strong>10,00 €</strong> da sua doação regular. Atualize os seus dados de pagamento na sua conta.</p>"),
        };

        /// <summary>Gets or sets the recipient address for the selected test send.</summary>
        [BindProperty]
        [Required]
        [EmailAddress]
        public string Recipient { get; set; } = string.Empty;

        /// <summary>Gets or sets the editable HTML template.</summary>
        [BindProperty]
        [Required]
        public string HtmlTemplate { get; set; } = EmailHtmlTemplate.DefaultTemplate;

        /// <summary>Gets or sets the page feedback message.</summary>
        [TempData]
        public string? StatusMessage { get; set; }

        /// <summary>Gets or sets the page error message.</summary>
        [TempData]
        public string? ErrorMessage { get; set; }

        /// <summary>Loads the currently saved template.</summary>
        public async Task OnGetAsync()
        {
            this.HtmlTemplate = await this.LoadTemplateAsync();
        }

        /// <summary>Sends one representative email using dummy values.</summary>
        public async Task<IActionResult> OnPostSendAsync(string emailType)
        {
            this.ModelState.Remove(nameof(this.HtmlTemplate));
            this.HtmlTemplate = await this.LoadTemplateAsync();
            EmailOption? selected = this.Emails.SingleOrDefault(item => item.Type == emailType);
            if (!this.ModelState.IsValid || selected == null)
            {
                this.ModelState.AddModelError(string.Empty, "Enter a valid recipient and select a listed email.");
                return this.Page();
            }

            if (!LocalEmailCapture.IsEnabled(this.configuration)
                && (!bool.TryParse(this.configuration["IsEmailEnabled"], out bool emailEnabled) || !emailEnabled))
            {
                this.ModelState.AddModelError(string.Empty, "Email sending is disabled for this tenant.");
                return this.Page();
            }

            if (!this.IsEmailConfigurationComplete())
            {
                this.ModelState.AddModelError(string.Empty, "Email settings are incomplete. Review the existing email test page before sending a sample.");
                return this.Page();
            }

            bool sent = this.mail.SendMail(selected.SampleHtml, selected.Subject, this.Recipient, null, null, this.configuration);
            if (sent)
            {
                this.logger.LogInformation("Administrator tested email type {EmailType}.", emailType);
                this.StatusMessage = $"Test email sent to {this.Recipient}.";
                return this.RedirectToPage();
            }

            this.logger.LogWarning("Administrator email test failed for type {EmailType}.", emailType);
            this.ErrorMessage = this.mail.LastSendError ?? "The test email could not be sent.";
            return this.Page();
        }

        /// <summary>Saves the tenant's shared HTML template and publishes a cache refresh.</summary>
        public async Task<IActionResult> OnPostSaveTemplateAsync()
        {
            this.ModelState.Remove(nameof(this.Recipient));
            if (string.IsNullOrWhiteSpace(this.HtmlTemplate) || !this.HtmlTemplate.Contains("{content}", StringComparison.Ordinal))
            {
                this.ModelState.AddModelError(nameof(this.HtmlTemplate), "The template must include the {content} placeholder.");
            }

            if (!this.ModelState.IsValid)
            {
                return this.Page();
            }

            Configuration? setting = await this.context.Configurations
                .SingleOrDefaultAsync(item => item.Name == EmailHtmlTemplate.ConfigurationKey);
            if (setting == null)
            {
                this.context.Configurations.Add(new Configuration
                {
                    Name = EmailHtmlTemplate.ConfigurationKey,
                    Value = this.HtmlTemplate,
                    Created = DateTime.UtcNow,
                });
            }
            else
            {
                setting.Value = this.HtmlTemplate;
            }

            await this.context.SaveChangesAsync();
            await this.invalidation.PublishAsync(this.HttpContext.RequestAborted);
            this.StatusMessage = "The email template was saved.";
            return this.RedirectToPage();
        }

        private async Task<string> LoadTemplateAsync()
        {
            string? configuredTemplate = this.configuration[EmailHtmlTemplate.ConfigurationKey];
            if (!string.IsNullOrWhiteSpace(configuredTemplate))
            {
                return EmailHtmlTemplate.NormalizeBranding(configuredTemplate);
            }

            Configuration? setting = await this.context.Configurations.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Name == EmailHtmlTemplate.ConfigurationKey);
            return EmailHtmlTemplate.NormalizeBranding(
                string.IsNullOrWhiteSpace(setting?.Value) ? EmailHtmlTemplate.DefaultTemplate : setting.Value);
        }

        private bool IsEmailConfigurationComplete()
        {
            string emailFrom = this.configuration["EmailFrom"] ?? string.Empty;
            if (string.IsNullOrWhiteSpace(emailFrom))
            {
                return false;
            }

            try
            {
                _ = new MailAddress(emailFrom);
            }
            catch (FormatException)
            {
                return false;
            }

            if (LocalEmailCapture.IsEnabled(this.configuration))
            {
                return true;
            }

            string? smtpPort = this.configuration["Smtp:Port"];
            if (string.IsNullOrWhiteSpace(this.configuration["Smtp:Host"])
                || !int.TryParse(smtpPort, out int port)
                || port < 1
                || port > 65535
                || !bool.TryParse(this.configuration["Smtp:UseCredentials"], out bool useCredentials)
                || !bool.TryParse(this.configuration["Smtp:EnableSsl"], out _))
            {
                return false;
            }

            return !useCredentials
                || (!string.IsNullOrWhiteSpace(this.configuration["Smtp:User"])
                    && !string.IsNullOrWhiteSpace(this.configuration["Smtp:Password"]));
        }

        /// <summary>Describes one email type and its safe sample content.</summary>
        public sealed record EmailOption(string Type, string Name, string Subject, string SampleHtml);
    }
}
