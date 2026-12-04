// -----------------------------------------------------------------------
// <copyright file="HomepageImageStorage.cs" company="Federação Portuguesa dos Bancos Alimentares Contra a Fome">
// Copyright (c) Federação Portuguesa dos Bancos Alimentares Contra a Fome. All rights reserved.
// </copyright>
// -----------------------------------------------------------------------

namespace BancoAlimentar.AlimentaEstaIdeia.Web.Services
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.Logging;
    using SkiaSharp;

    /// <summary>
    /// Stores homepage image sources and responsive WebP variants.
    /// </summary>
    public class HomepageImageStorage
    {
        private const long MaximumImageSizeBytes = 10 * 1024 * 1024;
        private const long MaximumDecodedPixelCount = 40 * 1000 * 1000;
        private static readonly int[] VariantWidths = [480, 768, 1200];
        private readonly string storagePath;
        private readonly ILogger<HomepageImageStorage> logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="HomepageImageStorage"/> class.
        /// </summary>
        /// <param name="environment">Web hosting environment.</param>
        /// <param name="configuration">Application configuration.</param>
        /// <param name="logger">Logger for image processing failures.</param>
        public HomepageImageStorage(IWebHostEnvironment environment, IConfiguration configuration, ILogger<HomepageImageStorage> logger)
        {
            this.logger = logger;
            string configuredPath = configuration["HomepageImages:StoragePath"];
            string homePath = Environment.GetEnvironmentVariable("HOME");
            this.storagePath = !string.IsNullOrWhiteSpace(configuredPath)
                ? Path.GetFullPath(configuredPath, environment.ContentRootPath)
                : !string.IsNullOrWhiteSpace(homePath)
                    ? Path.Combine(homePath, "data", "homepage-images")
                    : Path.Combine(environment.ContentRootPath, "App_Data", "homepage-images");
        }

        /// <summary>
        /// Gets the full path for a validated stored image filename.
        /// </summary>
        /// <param name="fileName">Generated server-side file name.</param>
        /// <returns>Image file path.</returns>
        public string GetPath(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) || Path.GetFileName(fileName) != fileName)
            {
                throw new ArgumentException("Invalid image file name.", nameof(fileName));
            }

            return Path.Combine(this.storagePath, fileName);
        }

        /// <summary>
        /// Stores an uploaded PNG or JPEG image and creates responsive WebP variants.
        /// </summary>
        /// <param name="file">Uploaded file.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Stored image metadata.</returns>
        public async Task<StoredHomepageImage> StoreAsync(IFormFile file, CancellationToken cancellationToken)
        {
            if (file == null || file.Length == 0 || file.Length > MaximumImageSizeBytes)
            {
                throw new InvalidDataException("The image must be between 1 byte and 10 MB.");
            }

            byte[] header = new byte[12];
            await using Stream input = file.OpenReadStream();
            int bytesRead = 0;
            while (bytesRead < header.Length)
            {
                int readCount = await input.ReadAsync(header.AsMemory(bytesRead), cancellationToken);
                if (readCount == 0)
                {
                    break;
                }

                bytesRead += readCount;
            }

            (string ContentType, string Extension)? imageType = GetImageType(header, bytesRead);
            if (imageType == null)
            {
                throw new InvalidDataException("Upload a PNG or JPEG image.");
            }

            string fileName = $"{Guid.NewGuid():N}{imageType.Value.Extension}";
            Directory.CreateDirectory(this.storagePath);
            string sourcePath = this.GetPath(fileName);
            input.Position = 0;
            await using (FileStream output = new FileStream(sourcePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await input.CopyToAsync(output, cancellationToken);
            }

            try
            {
                await this.CreateVariantsAsync(fileName, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                File.Delete(sourcePath);
                foreach (int width in VariantWidths)
                {
                    File.Delete(this.GetVariantPath(fileName, width));
                }

                throw;
            }
            catch (Exception exception)
            {
                this.logger.LogError(exception, "Failed to create WebP variants for homepage image {FileName}.", fileName);
                File.Delete(sourcePath);
                foreach (int width in VariantWidths)
                {
                    File.Delete(this.GetVariantPath(fileName, width));
                }

                throw new InvalidDataException("Upload a valid PNG or JPEG image.", exception);
            }

            return new StoredHomepageImage(fileName, imageType.Value.ContentType);
        }

        /// <summary>
        /// Gets or creates a responsive WebP variant, including for images uploaded before conversion was added.
        /// </summary>
        /// <param name="fileName">Stored source filename.</param>
        /// <param name="width">Requested variant width.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Path to the WebP variant.</returns>
        public async Task<string> GetOrCreateVariantPathAsync(string fileName, int width, CancellationToken cancellationToken)
        {
            if (Array.IndexOf(VariantWidths, width) < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width));
            }

            string variantPath = this.GetVariantPath(fileName, width);
            if (File.Exists(variantPath))
            {
                return variantPath;
            }

            await this.CreateVariantAsync(fileName, width, cancellationToken);
            return variantPath;
        }

        private static (string ContentType, string Extension)? GetImageType(byte[] header, int bytesRead)
        {
            if (bytesRead >= 8
                && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            {
                return ("image/png", ".png");
            }

            if (bytesRead >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            {
                return ("image/jpeg", ".jpg");
            }

            return null;
        }

        private string GetVariantPath(string fileName, int width)
        {
            string nameWithoutExtension = Path.GetFileNameWithoutExtension(fileName);
            return this.GetPath($"{nameWithoutExtension}-{width}.webp");
        }

        private async Task CreateVariantsAsync(string fileName, CancellationToken cancellationToken)
        {
            foreach (int width in VariantWidths)
            {
                await this.CreateVariantAsync(fileName, width, cancellationToken);
            }
        }

        private async Task CreateVariantAsync(string fileName, int width, CancellationToken cancellationToken)
        {
            string sourcePath = this.GetPath(fileName);
            if (!File.Exists(sourcePath))
            {
                throw new FileNotFoundException("Homepage image source was not found.", sourcePath);
            }

            cancellationToken.ThrowIfCancellationRequested();
            SKImageInfo sourceInfo = SKBitmap.DecodeBounds(sourcePath);
            if (sourceInfo.Width <= 0 || sourceInfo.Height <= 0 || (long)sourceInfo.Width * sourceInfo.Height > MaximumDecodedPixelCount)
            {
                throw new InvalidDataException("The homepage image dimensions are invalid or too large.");
            }

            using SKBitmap sourceImage = SKBitmap.Decode(sourcePath);
            if (sourceImage == null)
            {
                throw new InvalidDataException("The homepage image could not be decoded.");
            }

            int height = Math.Max(1, (int)Math.Round(sourceImage.Height * ((double)width / sourceImage.Width)));
            using SKBitmap resizedImage = sourceImage.Resize(
                new SKImageInfo(width, height),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            if (resizedImage == null)
            {
                throw new InvalidDataException("The homepage image could not be resized.");
            }

            using SKImage image = SKImage.FromBitmap(resizedImage);
            using SKData webpData = image.Encode(SKEncodedImageFormat.Webp, 82);
            await using FileStream output = new FileStream(this.GetVariantPath(fileName, width), FileMode.Create, FileAccess.Write, FileShare.None);
            webpData.SaveTo(output);
            await output.FlushAsync(cancellationToken);
        }
    }
}
