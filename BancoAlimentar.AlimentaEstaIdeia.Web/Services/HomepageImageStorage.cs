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
    using Azure.Storage.Blobs;
    using Azure.Storage.Blobs.Models;
    using Microsoft.AspNetCore.Hosting;
    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.Hosting;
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
        private readonly BlobContainerClient? blobContainer;
        private readonly bool useLocalStorage;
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
            string connectionString = configuration["AzureStorage:ConnectionString"];
            if (!string.IsNullOrWhiteSpace(connectionString) && !connectionString.Contains("#{", StringComparison.Ordinal))
            {
                string containerName = configuration["AzureStorage:HomepageImagesContainerName"] ?? "homepage-images";
                try
                {
                    this.blobContainer = new BlobContainerClient(connectionString, containerName);
                }
                catch (ArgumentException exception)
                {
                    this.logger.LogError(exception, "Azure Storage connection settings for homepage images are invalid.");
                }
            }

            this.useLocalStorage = environment.IsDevelopment() && this.blobContainer == null;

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
            if (!this.useLocalStorage && this.blobContainer == null)
            {
                throw new InvalidOperationException("AzureStorage:ConnectionString must be configured to upload homepage images outside Development.");
            }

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

            if (this.blobContainer != null)
            {
                try
                {
                    await this.UploadLocalFileAsync(fileName, sourcePath, imageType.Value.ContentType, cancellationToken);
                    foreach (int width in VariantWidths)
                    {
                        string variantName = GetVariantFileName(fileName, width);
                        await this.UploadLocalFileAsync(variantName, this.GetPath(variantName), "image/webp", cancellationToken);
                    }
                }
                catch
                {
                    File.Delete(sourcePath);
                    foreach (int width in VariantWidths)
                    {
                        File.Delete(this.GetVariantPath(fileName, width));
                    }

                    throw;
                }

                File.Delete(sourcePath);
                foreach (int width in VariantWidths)
                {
                    File.Delete(this.GetVariantPath(fileName, width));
                }
            }

            return new StoredHomepageImage(fileName, imageType.Value.ContentType);
        }

        /// <summary>
        /// Checks whether an image exists and migrates a legacy local image to Azure when needed.
        /// </summary>
        /// <param name="fileName">Stored server-generated image filename.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Whether the source image is available.</returns>
        public async Task<bool> ExistsAsync(string fileName, CancellationToken cancellationToken)
        {
            string path = this.GetPath(fileName);
            if (this.blobContainer == null)
            {
                return this.useLocalStorage && File.Exists(path);
            }

            if ((await this.blobContainer.GetBlobClient(fileName).ExistsAsync(cancellationToken)).Value)
            {
                return true;
            }

            if (!File.Exists(path))
            {
                return false;
            }

            await this.MigrateLegacyFileAsync(fileName, cancellationToken);
            return true;
        }

        /// <summary>
        /// Opens an uploaded source image from Azure or the local development store.
        /// </summary>
        /// <param name="fileName">Stored server-generated image filename.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The image stream, or null when the source is unavailable.</returns>
        public async Task<Stream> OpenReadAsync(string fileName, CancellationToken cancellationToken)
        {
            _ = this.GetPath(fileName);
            if (this.blobContainer == null)
            {
                string path = this.GetPath(fileName);
                return this.useLocalStorage && File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
            }

            BlobClient blob = this.blobContainer.GetBlobClient(fileName);
            if ((await blob.ExistsAsync(cancellationToken)).Value)
            {
                return await DownloadToMemoryAsync(blob, cancellationToken);
            }

            string legacyPath = this.GetPath(fileName);
            if (!File.Exists(legacyPath))
            {
                return null;
            }

            await this.MigrateLegacyFileAsync(fileName, cancellationToken);
            return await DownloadToMemoryAsync(blob, cancellationToken);
        }

        /// <summary>
        /// Opens a responsive WebP image, creating and uploading a missing legacy variant when needed.
        /// </summary>
        /// <param name="fileName">Stored server-generated image filename.</param>
        /// <param name="width">Requested responsive image width.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The image stream, or null when the source is unavailable.</returns>
        public async Task<Stream> OpenVariantAsync(string fileName, int width, CancellationToken cancellationToken)
        {
            _ = this.GetPath(fileName);
            if (Array.IndexOf(VariantWidths, width) < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width));
            }

            if (this.blobContainer == null)
            {
                if (!this.useLocalStorage || !File.Exists(this.GetPath(fileName)))
                {
                    return null;
                }

                string localVariantPath = await this.GetOrCreateVariantPathAsync(fileName, width, cancellationToken);
                return new FileStream(localVariantPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            }

            string variantName = GetVariantFileName(fileName, width);
            BlobClient variantBlob = this.blobContainer.GetBlobClient(variantName);
            if ((await variantBlob.ExistsAsync(cancellationToken)).Value)
            {
                return await DownloadToMemoryAsync(variantBlob, cancellationToken);
            }

            string sourcePath = this.GetPath(fileName);
            BlobContainerClient container = this.blobContainer ?? throw new InvalidOperationException("Azure Blob Storage is not configured.");
            if (File.Exists(sourcePath) && !(await container.GetBlobClient(fileName).ExistsAsync(cancellationToken)).Value)
            {
                await this.MigrateLegacyFileAsync(fileName, cancellationToken);
                return await DownloadToMemoryAsync(variantBlob, cancellationToken);
            }

            bool sourceWasAlreadyLocal = File.Exists(sourcePath);
            sourcePath = await this.EnsureLocalSourceAsync(fileName, cancellationToken);
            if (sourcePath == null)
            {
                return null;
            }

            string variantPath = this.GetVariantPath(fileName, width);
            bool variantWasAlreadyLocal = File.Exists(variantPath);
            string generatedVariantPath = await this.GetOrCreateVariantPathAsync(fileName, width, cancellationToken);
            try
            {
                await this.UploadLocalFileAsync(variantName, generatedVariantPath, "image/webp", cancellationToken);
                return await DownloadToMemoryAsync(variantBlob, cancellationToken);
            }
            finally
            {
                if (!variantWasAlreadyLocal)
                {
                    File.Delete(generatedVariantPath);
                }

                if (!sourceWasAlreadyLocal)
                {
                    File.Delete(sourcePath);
                }
            }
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

        private static async Task<Stream> DownloadToMemoryAsync(BlobClient blob, CancellationToken cancellationToken)
        {
            var response = await blob.DownloadContentAsync(cancellationToken);
            return response.Value.Content.ToStream();
        }

        private static string GetContentType(string fileName)
        {
            return string.Equals(Path.GetExtension(fileName), ".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";
        }

        private static string GetVariantFileName(string fileName, int width)
        {
            string nameWithoutExtension = Path.GetFileNameWithoutExtension(fileName);
            return $"{nameWithoutExtension}-{width}.webp";
        }

        private string GetVariantPath(string fileName, int width)
        {
            return this.GetPath(GetVariantFileName(fileName, width));
        }

        private async Task UploadLocalFileAsync(string blobName, string path, string contentType, CancellationToken cancellationToken)
        {
            BlobContainerClient container = this.blobContainer ?? throw new InvalidOperationException("Azure Blob Storage is not configured.");
            await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
            await using FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var options = new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
            };
            await container.GetBlobClient(blobName).UploadAsync(input, options, cancellationToken);
        }

        private async Task<string> EnsureLocalSourceAsync(string fileName, CancellationToken cancellationToken)
        {
            string sourcePath = this.GetPath(fileName);
            if (File.Exists(sourcePath))
            {
                return sourcePath;
            }

            BlobContainerClient container = this.blobContainer ?? throw new InvalidOperationException("Azure Blob Storage is not configured.");
            BlobClient sourceBlob = container.GetBlobClient(fileName);
            if (!(await sourceBlob.ExistsAsync(cancellationToken)).Value)
            {
                return null;
            }

            Directory.CreateDirectory(this.storagePath);
            var response = await sourceBlob.DownloadContentAsync(cancellationToken);
            await File.WriteAllBytesAsync(sourcePath, response.Value.Content.ToArray(), cancellationToken);
            return sourcePath;
        }

        private async Task MigrateLegacyFileAsync(string fileName, CancellationToken cancellationToken)
        {
            string sourcePath = this.GetPath(fileName);
            await this.UploadLocalFileAsync(fileName, sourcePath, GetContentType(fileName), cancellationToken);
            foreach (int width in VariantWidths)
            {
                string variantPath = this.GetVariantPath(fileName, width);
                if (!File.Exists(variantPath))
                {
                    await this.CreateVariantAsync(fileName, width, cancellationToken);
                }

                await this.UploadLocalFileAsync(GetVariantFileName(fileName, width), variantPath, "image/webp", cancellationToken);
            }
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
