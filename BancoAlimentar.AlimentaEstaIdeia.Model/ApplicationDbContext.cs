// <copyright file="ApplicationDbContext.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>

namespace BancoAlimentar.AlimentaEstaIdeia.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model.Identity;
    using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// Default DbContext for the project.
    /// </summary>
    public class ApplicationDbContext : IdentityDbContext<
        WebUser, ApplicationRole, string,
        ApplicationUserClaim, ApplicationUserRole, ApplicationUserLogin,
        ApplicationRoleClaim, ApplicationUserToken>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ApplicationDbContext"/> class.
        /// </summary>
        /// <param name="options">DbContextOptions.</param>
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="WebUser"/>.
        /// </summary>
        public DbSet<WebUser> WebUser { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="Donation"/>.
        /// </summary>
        public DbSet<Donation> Donations { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="DonationItem"/>.
        /// </summary>
        public DbSet<DonationItem> DonationItems { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="DonorAddress"/>.
        /// </summary>
        public DbSet<DonorAddress> DonorAddresses { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="FoodBank"/>.
        /// </summary>
        public DbSet<FoodBank> FoodBanks { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="ProductCatalogue"/>.
        /// </summary>
        public DbSet<ProductCatalogue> ProductCatalogues { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="Invoice"/>.
        /// </summary>
        public DbSet<Invoice> Invoices { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="PayPalPayment"/>.
        /// </summary>
        public DbSet<PayPalPayment> PayPalPayments { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="MultiBankPayment"/>.
        /// </summary>
        public DbSet<MultiBankPayment> MultiBankPayments { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="CreditCardPayment"/>.
        /// </summary>
        public DbSet<CreditCardPayment> CreditCardPayments { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="MBWayPayment"/>.
        /// </summary>
        public DbSet<MBWayPayment> MBWayPayments { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="BasePayment"/>.
        /// </summary>
        public DbSet<BasePayment> Payments { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="Campaign"/>.
        /// </summary>
        public DbSet<Campaign> Campaigns { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="Subscription"/>.
        /// </summary>
        public DbSet<Subscription> Subscriptions { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="SubscriptionDonations"/>.
        /// </summary>
        public DbSet<SubscriptionDonations> SubscriptionDonations { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="Referral"/>.
        /// </summary>
        public DbSet<Referral> Referrals { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="ReferralLinkOpen"/>.
        /// </summary>
        public DbSet<ReferralLinkOpen> ReferralLinkOpens { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="UserLoginEvent"/>.
        /// </summary>
        public DbSet<UserLoginEvent> UserLoginEvents { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="PaymentNotifications"/>.
        /// </summary>
        public DbSet<PaymentNotifications> PaymentNotifications { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="EmailCommunication"/> records.
        /// </summary>
        public DbSet<EmailCommunication> EmailCommunications { get; set; }

        /// <summary>
        /// Gets or sets the uploaded homepage image versions.
        /// </summary>
        public DbSet<HomepageImageVersion> HomepageImageVersions { get; set; }

        /// <summary>
        /// Gets or sets the <see cref="DbSet{TEntity}"/> for the <see cref="Configuration"/>.
        /// </summary>
        public DbSet<Configuration> Configurations { get; set; }

        /// <summary>Gets or sets administrator notifications.</summary>
        public DbSet<AdminNotification> AdminNotifications { get; set; }

        /// <inheritdoc />
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            this.UpdateDonationPeriodoOficial();
            this.RejectOrphanDonationItems();
            this.UpdateDonationConcurrencyTokens();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        /// <inheritdoc />
        public override Task<int> SaveChangesAsync(
            bool acceptAllChangesOnSuccess,
            CancellationToken cancellationToken = default)
        {
            this.UpdateDonationPeriodoOficial();
            this.RejectOrphanDonationItems();
            this.UpdateDonationConcurrencyTokens();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        /// <summary>
        /// This method is beging called when the model is created in runtime.
        /// </summary>
        /// <param name="builder">A reference to the <see cref="ModelBuilder"/>.</param>
        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<Invoice>()
                .HasIndex("DonationId")
                .IsUnique();

            builder.Entity<Invoice>()
                .HasIndex(invoice => new { invoice.Year, invoice.SequenceScope, invoice.Sequence })
                .IsUnique();

            builder.Entity<PaymentNotifications>()
                .HasIndex("PaymentId", "NotificationType")
                .IsUnique()
                .HasFilter("[PaymentId] IS NOT NULL");

            builder.Entity<PaymentNotifications>()
                .Property(notification => notification.LastError)
                .HasMaxLength(2048);

            builder.Entity<PaymentNotifications>()
                .Property(notification => notification.RowVersion)
                .IsRowVersion();

            builder.Entity<AdminNotification>(entity =>
            {
                entity.Property(notification => notification.Title).HasMaxLength(200).IsRequired();
                entity.Property(notification => notification.Details).HasMaxLength(2000).IsRequired();
                entity.Property(notification => notification.RequestId).HasMaxLength(128);
                entity.Property(notification => notification.IdempotencyKey).HasMaxLength(200).IsRequired();
                entity.HasIndex(notification => notification.IdempotencyKey).IsUnique();
                entity.HasIndex(notification => new { notification.IsRead, notification.CreatedAtUtc });
            });

            builder.Entity<EasyPayBaseClass>()
                .Property(payment => payment.EasyPayPaymentId)
                .HasMaxLength(128);

            builder.Entity<EasyPayBaseClass>()
                .HasIndex(payment => payment.EasyPayPaymentId)
                .IsUnique()
                .HasFilter("[EasyPayPaymentId] IS NOT NULL");

            builder.Entity<EmailCommunication>(entity =>
            {
                entity.Property(item => item.FromAddress).HasMaxLength(320).IsRequired();
                entity.Property(item => item.ToAddress).HasMaxLength(320).IsRequired();
                entity.Property(item => item.Subject).HasMaxLength(998);
                entity.HasIndex(item => item.SentAtUtc);
                entity.HasIndex(item => item.UserId);
                entity.HasIndex(item => item.PaymentId);
                entity.HasOne(item => item.User)
                    .WithMany()
                    .HasForeignKey(item => item.UserId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(item => item.Payment)
                    .WithMany()
                    .HasForeignKey(item => item.PaymentId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<HomepageImageVersion>(entity =>
            {
                entity.Property(image => image.FileName).HasMaxLength(128).IsRequired();
                entity.Property(image => image.ContentType).HasMaxLength(64).IsRequired();
                entity.Property(image => image.UploadedByUserId).HasMaxLength(450).IsRequired();
                entity.Property(image => image.UploadedByName).HasMaxLength(256).IsRequired();
                entity.HasIndex(image => image.IsCurrent)
                    .IsUnique()
                    .HasFilter("[IsCurrent] = 1");
                entity.HasIndex(image => image.UploadedAtUtc);
            });

            builder.Entity<WebUser>(b =>
            {
                // Each User can have many UserClaims
                b.HasMany(e => e.Claims)
                    .WithOne(e => e.User)
                    .HasForeignKey(uc => uc.UserId)
                    .IsRequired();

                // Each User can have many UserLogins
                b.HasMany(e => e.Logins)
                    .WithOne(e => e.User)
                    .HasForeignKey(ul => ul.UserId)
                    .IsRequired();

                // Each User can have many UserTokens
                b.HasMany(e => e.Tokens)
                    .WithOne(e => e.User)
                    .HasForeignKey(ut => ut.UserId)
                    .IsRequired();

                // Each User can have many entries in the UserRole join table
                b.HasMany(e => e.UserRoles)
                    .WithOne(e => e.User)
                    .HasForeignKey(ur => ur.UserId)
                    .IsRequired();
            });

            builder.Entity<ApplicationRole>(b =>
            {
                // Each Role can have many entries in the UserRole join table
                b.HasMany(e => e.UserRoles)
                    .WithOne(e => e.Role)
                    .HasForeignKey(ur => ur.RoleId)
                    .IsRequired();

                // Each Role can have many associated RoleClaims
                b.HasMany(e => e.RoleClaims)
                    .WithOne(e => e.Role)
                    .HasForeignKey(rc => rc.RoleId)
                    .IsRequired();
            });

            builder.Entity<Referral>(r =>
            {
                r.HasIndex(e => e.Code)
                    .IsUnique()
                    .HasFilter("[Code] IS NOT NULL");

                r.HasMany(e => e.Donations)
                   .WithOne(d => d.ReferralEntity)
                   .HasForeignKey("ReferralId");

                r.HasMany(e => e.LinkOpens)
                    .WithOne(o => o.Referral)
                    .HasForeignKey(o => o.ReferralId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<ReferralLinkOpen>(o =>
            {
                o.HasIndex(x => x.OpenedAtUtc);
                o.HasIndex(x => new { x.ReferralId, x.OpenedAtUtc });
            });

            builder.Entity<Donation>(r =>
            {
                r.Property(e => e.ConcurrencyToken)
                    .IsConcurrencyToken();

                r.HasMany(e => e.PaymentList)
                    .WithOne(payment => payment.Donation)
                    .HasForeignKey("DonationId");

                r.HasOne(e => e.ConfirmedPayment)
                     .WithOne()
                     .HasForeignKey(typeof(Donation), "ConfirmedPaymentId");

                r.HasOne(e => e.Campaign)
                    .WithMany()
                    .HasForeignKey(e => e.CampaignId);
            });

            builder.Entity<BasePayment>(payment =>
            {
                payment.Property(value => value.TransactionKey)
                    .IsConcurrencyToken();
                payment.Property<int?>("DonationId")
                    .IsConcurrencyToken();
            });

            builder.Entity<DonationItem>(item =>
            {
                item.HasOne(i => i.Donation)
                    .WithMany(d => d.DonationItems)
                    .HasForeignKey("DonationId")
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<UserLoginEvent>(e =>
            {
                e.HasIndex(x => x.OccurredAtUtc);
                e.HasIndex(x => new { x.CampaignId, x.LoginProvider });
                e.HasOne(x => x.User)
                    .WithMany()
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasOne(x => x.Campaign)
                    .WithMany()
                    .HasForeignKey(x => x.CampaignId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            // builder.Entity<Donation>()
            //   .HasOne(d => d.ConfirmedPayment)
            //   .WithOne()
            //   .HasForeignKey<BasePayment>(bp => bp.Donation);
        }

        private void UpdateDonationPeriodoOficial()
        {
            var donationEntries = this.ChangeTracker.Entries<Donation>()
                .Where(entry => entry.State == EntityState.Added || entry.State == EntityState.Modified)
                .ToList();

            if (donationEntries.Count == 0)
            {
                return;
            }

            var campaignIds = donationEntries
                .Select(entry => entry.Entity.CampaignId)
                .Where(id => id.HasValue)
                .Select(id => id.Value)
                .Distinct()
                .ToList();

            var campaignsById = campaignIds.Count == 0
                ? new Dictionary<int, Campaign>()
                : this.Campaigns
                    .AsNoTracking()
                    .Where(campaign => campaignIds.Contains(campaign.Id))
                    .ToDictionary(campaign => campaign.Id);

            foreach (var entry in donationEntries)
            {
                Donation donation = entry.Entity;
                if (!donation.CampaignId.HasValue
                    || !campaignsById.TryGetValue(donation.CampaignId.Value, out Campaign campaign))
                {
                    donation.PeriodoOficial = false;
                    continue;
                }

                donation.PeriodoOficial = DonationPeriodoOficial.IsWithinOfficialPeriod(
                    donation.DonationDate,
                    campaign);
            }
        }

        private void UpdateDonationConcurrencyTokens()
        {
            foreach (var entry in this.ChangeTracker.Entries<Donation>()
                         .Where(entry => entry.State == EntityState.Added || entry.State == EntityState.Modified))
            {
                entry.Entity.ConcurrencyToken = Guid.NewGuid();
            }
        }

        private void RejectOrphanDonationItems()
        {
            var orphanItems = this.ChangeTracker.Entries<DonationItem>()
                .Where(entry => entry.State == EntityState.Added || entry.State == EntityState.Modified)
                .Where(entry => entry.Entity.Donation == null)
                .Select(entry => entry.Entity)
                .ToList();

            if (orphanItems.Count > 0)
            {
                throw new InvalidOperationException(
                    "DonationItem rows must be linked to a Donation before they are saved.");
            }
        }
    }
}
