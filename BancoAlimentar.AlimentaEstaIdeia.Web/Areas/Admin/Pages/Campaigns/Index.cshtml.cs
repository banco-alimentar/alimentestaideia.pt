// -----------------------------------------------------------------------
// <copyright file="Index.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Admin.Pages.Campaigns
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// Lists campaigns.
    /// </summary>
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext context;

        /// <summary>
        /// Initializes a new instance of the <see cref="IndexModel"/> class.
        /// </summary>
        /// <param name="context">Application database context.</param>
        public IndexModel(ApplicationDbContext context)
        {
            this.context = context;
        }

        /// <summary>
        /// Gets or sets the list of campaigns.
        /// </summary>
        public IList<Campaign> Campaign { get; set; } = new List<Campaign>();

        /// <summary>
        /// Gets the next scheduled campaign.
        /// </summary>
        public Campaign NextCampaign { get; private set; }

        /// <summary>
        /// Loads campaigns.
        /// </summary>
        public async Task OnGetAsync()
        {
            DateTime now = DateTime.Now;
            this.Campaign = await this.context.Campaigns.AsNoTracking()
                .OrderByDescending(campaign => campaign.Start)
                .ThenByDescending(campaign => campaign.Id)
                .ToListAsync();
            this.NextCampaign = await this.context.Campaigns.AsNoTracking()
                .Where(campaign => !campaign.IsDefaultCampaign && campaign.Start > now)
                .OrderBy(campaign => campaign.Start)
                .ThenBy(campaign => campaign.Id)
                .FirstOrDefaultAsync();
        }
    }
}
