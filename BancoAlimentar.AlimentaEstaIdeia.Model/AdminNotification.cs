// -----------------------------------------------------------------------
// <copyright file="AdminNotification.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Model
{
    using System;

    /// <summary>
    /// A durable notification for tenant administrators.
    /// </summary>
    public class AdminNotification
    {
        /// <summary>Gets or sets the notification identifier.</summary>
        public int Id { get; set; }

        /// <summary>Gets or sets the notification type.</summary>
        public AdminNotificationType Type { get; set; }

        /// <summary>Gets or sets the notification title.</summary>
        public string Title { get; set; }

        /// <summary>Gets or sets safe diagnostic details.</summary>
        public string Details { get; set; }

        /// <summary>Gets or sets the UTC creation time.</summary>
        public DateTime CreatedAtUtc { get; set; }

        /// <summary>Gets or sets a value indicating whether the notification has been read.</summary>
        public bool IsRead { get; set; }

        /// <summary>Gets or sets the related donation identifier, when available.</summary>
        public int? DonationId { get; set; }

        /// <summary>Gets or sets the related payment identifier, when available.</summary>
        public int? PaymentId { get; set; }

        /// <summary>Gets or sets a request identifier, when available.</summary>
        public string RequestId { get; set; }

        /// <summary>Gets or sets the unique idempotency key.</summary>
        public string IdempotencyKey { get; set; }
    }
}
