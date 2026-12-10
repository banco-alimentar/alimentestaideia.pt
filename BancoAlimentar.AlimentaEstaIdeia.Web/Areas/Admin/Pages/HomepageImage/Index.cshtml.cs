// -----------------------------------------------------------------------
// <copyright file="Index.cshtml.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Areas.Admin.Pages.HomepageImage
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.IO;
    using System.Linq;
    using System.Security.Claims;
    using System.Threading;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using BancoAlimentar.AlimentaEstaIdeia.Web;
    using BancoAlimentar.AlimentaEstaIdeia.Web.Services;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.RazorPages;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Localization;
    using Microsoft.Extensions.Logging;

    /// <summary>
    /// Manages the homepage central image and its version history.
    /// </summary>
    [RequestSizeLimit(11 * 1024 * 1024)]
    public class IndexModel : PageModel
    {
        private readonly ApplicationDbContext context;
        private readonly HomepageImageStorage imageStorage;
        private readonly IStringLocalizer<AdminSharedResources> localizer;
        private readonly IWebHostEnvironment environment;
        private readonly ILogger<IndexModel> logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="IndexModel"/> class.
        /// </summary>
        /// <param name="context">Application database context.</param>
        /// <param name="imageStorage">Homepage image storage.</param>
        /// <param name="localizer">Admin shared localizer.</param>
        /// <param name="environment">Web hosting environment.</param>
        /// <param name="logger">Logger for image storage failures.</param>
        public IndexModel(
            ApplicationDbContext context,
            HomepageImageStorage imageStorage,
            IStringLocalizer<AdminSharedResources> localizer,
            IWebHostEnvironment environment,
            ILogger<IndexModel> logger)
        {
            this.context = context;
            this.imageStorage = imageStorage;
            this.localizer = localizer;
            this.environment = environment;
            this.logger = logger;
        }

        /// <summary>
        /// Gets the uploaded homepage image versions.
        /// </summary>
        public System.Collections.Generic.IList<HomepageImageVersion> ImageVersions { get; private set; } = new System.Collections.Generic.List<HomepageImageVersion>();

        /// <summary>
        /// Gets image versions whose original file is unavailable.
        /// </summary>
        public ISet<int> UnavailableImageIds { get; } = new HashSet<int>();

        /// <summary>
        /// Gets or sets an uploaded homepage image.
        /// </summary>
        [BindProperty]
        public IFormFile UploadedImage { get; set; }

        /// <summary>
        /// Loads the image version history.
        /// </summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        public async Task OnGetAsync(CancellationToken cancellationToken)
        {
            await this.LoadPageDataAsync(cancellationToken);
        }

        /// <summary>
        /// Uploads and selects a new homepage image version.
        /// </summary>
        /// <param name="cancellationToken">Request cancellation token.</param>
        /// <returns>The current page or a redirect after success.</returns>
        public async Task<IActionResult> OnPostUploadAsync(CancellationToken cancellationToken)
        {
            StoredHomepageImage storedImage;
            try
            {
                storedImage = await this.imageStorage.StoreAsync(this.UploadedImage, cancellationToken);
            }
            catch (InvalidDataException exception)
            {
                string errorKey = exception.Message.Contains("10 MB", StringComparison.Ordinal)
                    ? "HomepageImageUploadInvalidSize"
                    : "HomepageImageUploadInvalidType";
                this.ModelState.AddModelError(nameof(this.UploadedImage), this.localizer[errorKey]?.Value ?? errorKey);
                await this.LoadPageDataAsync(cancellationToken);
                return this.Page();
            }

            DateTime uploadedAtUtc = DateTime.UtcNow;
            string uploadedByUserId = this.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? this.User.Identity?.Name ?? "unknown";
            string uploadedByName = this.User.Identity?.Name ?? "unknown";
            var executionStrategy = this.context.Database.CreateExecutionStrategy();
            await executionStrategy.ExecuteAsync(async () =>
            {
                this.context.ChangeTracker.Clear();
                await using var transaction = await this.context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                foreach (HomepageImageVersion currentImage in await this.context.HomepageImageVersions.Where(image => image.IsCurrent).ToListAsync(cancellationToken))
                {
                    currentImage.IsCurrent = false;
                }

                await this.context.SaveChangesAsync(cancellationToken);
                var uploadedImageVersion = new HomepageImageVersion
                {
                    FileName = storedImage.FileName,
                    ContentType = storedImage.ContentType,
                    UploadedAtUtc = uploadedAtUtc,
                    UploadedByUserId = uploadedByUserId,
                    UploadedByName = uploadedByName,
                    IsCurrent = true,
                };
                this.context.HomepageImageVersions.Add(uploadedImageVersion);
                await this.context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            });

            this.TempData["HomepageImageStatus"] = "Uploaded";
            return this.RedirectToPage();
        }

        /// <summary>
        /// Selects an earlier uploaded image version.
        /// </summary>
        /// <param name="id">Image version identifier.</param>
        /// <param name="cancellationToken">Request cancellation token.</param>
        /// <returns>A redirect to the image page with the restore result.</returns>
        public async Task<IActionResult> OnPostRestoreAsync(int id, CancellationToken cancellationToken)
        {
            HomepageImageVersion imageToRestore = await this.context.HomepageImageVersions.AsNoTracking()
                .FirstOrDefaultAsync(image => image.Id == id, cancellationToken);
            if (imageToRestore == null || !await this.imageStorage.ExistsAsync(imageToRestore.FileName, cancellationToken))
            {
                this.TempData["HomepageImageStatus"] = "Unavailable";
                return this.RedirectToPage();
            }

            bool restored = false;
            var executionStrategy = this.context.Database.CreateExecutionStrategy();
            await executionStrategy.ExecuteAsync(async () =>
            {
                restored = false;
                this.context.ChangeTracker.Clear();
                await using var transaction = await this.context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                HomepageImageVersion selectedImage = await this.context.HomepageImageVersions.FirstOrDefaultAsync(image => image.Id == id, cancellationToken);
                if (selectedImage == null)
                {
                    return;
                }

                foreach (HomepageImageVersion image in await this.context.HomepageImageVersions.Where(image => image.IsCurrent).ToListAsync(cancellationToken))
                {
                    image.IsCurrent = false;
                }

                await this.context.SaveChangesAsync(cancellationToken);
                selectedImage.IsCurrent = true;
                await this.context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                restored = true;
            });

            if (!restored)
            {
                this.TempData["HomepageImageStatus"] = "Unavailable";
                return this.RedirectToPage();
            }

            this.TempData["HomepageImageStatus"] = "Restored";
            return this.RedirectToPage();
        }

        /// <summary>
        /// Serves an uploaded version for its admin preview.
        /// </summary>
        /// <param name="id">Image version identifier.</param>
        /// <param name="cancellationToken">Request cancellation token.</param>
        /// <returns>The source image or the bundled local fallback.</returns>
        public async Task<IActionResult> OnGetImageAsync(int id, CancellationToken cancellationToken)
        {
            try
            {
                HomepageImageVersion image = await this.context.HomepageImageVersions.AsNoTracking().FirstOrDefaultAsync(version => version.Id == id, cancellationToken);
                if (image == null)
                {
                    return this.FallbackPreview();
                }

                Stream imageStream = await this.imageStorage.OpenReadAsync(image.FileName, cancellationToken);
                if (imageStream != null)
                {
                    this.Response.Headers["Cache-Control"] = "no-store";
                    this.Response.Headers["X-Content-Type-Options"] = "nosniff";
                    return this.File(imageStream, image.ContentType);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                this.logger.LogWarning(exception, "Could not load admin preview for homepage image version {ImageVersionId}.", id);
            }

            return this.FallbackPreview();
        }

        private async Task LoadPageDataAsync(CancellationToken cancellationToken)
        {
            this.ImageVersions = await this.context.HomepageImageVersions.AsNoTracking()
                .OrderByDescending(image => image.IsCurrent)
                .ThenByDescending(image => image.UploadedAtUtc)
                .ThenByDescending(image => image.Id)
                .ToListAsync();
            foreach (HomepageImageVersion image in this.ImageVersions)
            {
                try
                {
                    if (!await this.imageStorage.ExistsAsync(image.FileName, cancellationToken))
                    {
                        this.UnavailableImageIds.Add(image.Id);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    this.UnavailableImageIds.Add(image.Id);
                    this.logger.LogWarning(exception, "Could not verify homepage image version {ImageVersionId} in storage.", image.Id);
                }
            }
        }

        private IActionResult FallbackPreview()
        {
            string fallbackPath = System.IO.Path.Combine(this.environment.WebRootPath, "img", "comida.png");
            this.Response.Headers["Cache-Control"] = "no-store";
            this.Response.Headers["X-Content-Type-Options"] = "nosniff";
            this.Response.Headers["X-Homepage-Image-Fallback"] = "true";
            return this.PhysicalFile(fallbackPath, "image/png");
        }
    }
}
