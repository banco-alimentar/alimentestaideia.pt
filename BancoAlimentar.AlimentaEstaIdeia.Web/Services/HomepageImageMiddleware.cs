// -----------------------------------------------------------------------
// <copyright file="HomepageImageMiddleware.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Services
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using BancoAlimentar.AlimentaEstaIdeia.Model;
    using Microsoft.AspNetCore.Http;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Logging;

    /// <summary>
    /// Serves the selected homepage image without allowing caches to retain an old version.
    /// </summary>
    public class HomepageImageMiddleware
    {
        private readonly RequestDelegate next;
        private readonly ILogger<HomepageImageMiddleware> logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="HomepageImageMiddleware"/> class.
        /// </summary>
        /// <param name="next">Next middleware.</param>
        /// <param name="logger">Logger for image storage failures.</param>
        public HomepageImageMiddleware(RequestDelegate next, ILogger<HomepageImageMiddleware> logger)
        {
            this.next = next;
            this.logger = logger;
        }

        /// <summary>
        /// Serves the selected uploaded image or falls through to the original static image.
        /// </summary>
        /// <param name="context">HTTP context.</param>
        /// <param name="dbContext">Application database context.</param>
        /// <param name="storage">Image storage.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        public async Task InvokeAsync(HttpContext context, ApplicationDbContext dbContext, HomepageImageStorage storage)
        {
            if (!string.Equals(context.Request.Path.Value, "/img/comida.png", StringComparison.OrdinalIgnoreCase))
            {
                await this.next(context);
                return;
            }

            try
            {
                HomepageImageVersion? selectedImage = await dbContext.HomepageImageVersions
                    .AsNoTracking()
                    .Where(image => image.IsCurrent)
                    .OrderByDescending(image => image.UploadedAtUtc)
                    .ThenByDescending(image => image.Id)
                    .FirstOrDefaultAsync(context.RequestAborted);

                if (selectedImage == null)
                {
                    await this.next(context);
                    return;
                }

                Stream imageStream = await storage.OpenReadAsync(selectedImage.FileName, context.RequestAborted);
                if (imageStream == null)
                {
                    await this.next(context);
                    return;
                }

                await using (imageStream)
                {
                    context.Response.ContentType = selectedImage.ContentType;
                    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                    context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
                    context.Response.Headers["Pragma"] = "no-cache";
                    context.Response.Headers["Expires"] = "0";
                    await imageStream.CopyToAsync(context.Response.Body, context.RequestAborted);
                }
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                this.logger.LogWarning(exception, "Failed to load the homepage image; serving the bundled local image.");
                if (!context.Response.HasStarted)
                {
                    await this.next(context);
                }
            }
        }
    }
}
