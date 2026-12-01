// -----------------------------------------------------------------------
// <copyright file="HomepageImage.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Pages
{
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// Serves responsive WebP versions of the homepage central image.
    /// </summary>
    public class HomepageImageModel : PageModel
    {
        private readonly ApplicationDbContext context;
        private readonly HomepageImageStorage imageStorage;

        /// <summary>
        /// Initializes a new instance of the <see cref="HomepageImageModel"/> class.
        /// </summary>
        /// <param name="context">Application database context.</param>
        /// <param name="imageStorage">Homepage image storage.</param>
        public HomepageImageModel(ApplicationDbContext context, HomepageImageStorage imageStorage)
        {
            this.context = context;
            this.imageStorage = imageStorage;
        }

        /// <summary>
        /// Serves a generated WebP image variant.
        /// </summary>
        /// <param name="id">Image version identifier.</param>
        /// <param name="width">Requested responsive image width.</param>
        /// <param name="cancellationToken">Request cancellation token.</param>
        /// <returns>The WebP image or a not-found result.</returns>
        public async Task<IActionResult> OnGetAsync(int id, int width, CancellationToken cancellationToken)
        {
            if (!new[] { 480, 768, 1200 }.Contains(width))
            {
                return this.NotFound();
            }

            if (id == 0)
            {
                return this.NotFound();
            }

            HomepageImageVersion image = await this.context.HomepageImageVersions.AsNoTracking()
                .FirstOrDefaultAsync(version => version.Id == id, cancellationToken);
            if (image == null || !System.IO.File.Exists(this.imageStorage.GetPath(image.FileName)))
            {
                return this.NotFound();
            }

            string path = await this.imageStorage.GetOrCreateVariantPathAsync(image.FileName, width, cancellationToken);
            this.Response.Headers["Cache-Control"] = "public,max-age=31536000,immutable";
            return this.PhysicalFile(path, "image/webp");
        }
    }
}
