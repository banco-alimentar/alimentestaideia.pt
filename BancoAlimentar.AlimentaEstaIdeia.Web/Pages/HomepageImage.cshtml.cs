// -----------------------------------------------------------------------
// <copyright file="HomepageImage.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Pages
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Logging;

    /// <summary>
    /// Serves responsive WebP versions of the homepage image, with a local fallback.
    /// </summary>
    public class HomepageImageModel : PageModel
    {
        private readonly ApplicationDbContext context;
        private readonly HomepageImageStorage imageStorage;
        private readonly IWebHostEnvironment environment;
        private readonly ILogger<HomepageImageModel> logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="HomepageImageModel"/> class.
        /// </summary>
        /// <param name="context">Application database context.</param>
        /// <param name="imageStorage">Homepage image storage.</param>
        /// <param name="environment">Web hosting environment.</param>
        /// <param name="logger">Logger for image storage failures.</param>
        public HomepageImageModel(
            ApplicationDbContext context,
            HomepageImageStorage imageStorage,
            IWebHostEnvironment environment,
            ILogger<HomepageImageModel> logger)
        {
            this.context = context;
            this.imageStorage = imageStorage;
            this.environment = environment;
            this.logger = logger;
        }

        /// <summary>
        /// Serves a generated WebP image variant.
        /// </summary>
        /// <param name="id">Image version identifier.</param>
        /// <param name="width">Requested responsive image width.</param>
        /// <param name="cancellationToken">Request cancellation token.</param>
        /// <returns>The uploaded WebP image or a bundled local fallback.</returns>
        public async Task<IActionResult> OnGetAsync(int id, int width, CancellationToken cancellationToken)
        {
            if (!new[] { 480, 768, 1200 }.Contains(width))
            {
                return this.FallbackImage(1200);
            }

            try
            {
                HomepageImageVersion image = await this.context.HomepageImageVersions.AsNoTracking()
                    .FirstOrDefaultAsync(version => version.Id == id, cancellationToken);
                if (image == null)
                {
                    return this.FallbackImage(width);
                }

                Stream imageStream = await this.imageStorage.OpenVariantAsync(image.FileName, width, cancellationToken);
                if (imageStream == null)
                {
                    return this.FallbackImage(width);
                }

                this.Response.Headers["Cache-Control"] = "public,max-age=31536000,immutable";
                this.Response.Headers["X-Content-Type-Options"] = "nosniff";
                return this.File(imageStream, "image/webp");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                this.logger.LogWarning(exception, "Failed to load homepage image version {ImageVersionId}; serving the local fallback image.", id);
                return this.FallbackImage(width);
            }
        }

        private IActionResult FallbackImage(int width)
        {
            this.Response.Headers["Cache-Control"] = "no-store";
            this.Response.Headers["X-Content-Type-Options"] = "nosniff";
            string fileName = $"comida-{width}.webp";
            string path = System.IO.Path.Combine(this.environment.WebRootPath, "img", fileName);
            if (!System.IO.File.Exists(path))
            {
                this.logger.LogCritical("Local homepage fallback image {ImagePath} is missing.", path);
                return this.StatusCode(503);
            }

            return this.PhysicalFile(path, "image/webp");
        }
    }
}
