using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Playwright;

namespace ArggonStores.E2E.Tests;

[Trait("Category", "E2E")]
public sealed class ProductImagesJourneyTests(E2EAppHostFixture fixture) : PlaywrightPageTestBase(fixture)
{
    private const string StoreSubdomain = "principal";

    private const string SeededProductName = "Leche Entera 1L";

    private const string RedPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mO4I2LzHwAFKAIsz1ZnywAAAABJRU5ErkJggg==";
    private const string BluePngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mMQiTrxHwAD8gI2TRjKhgAAAABJRU5ErkJggg==";
    private const string GreenPngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mMQWWDzHwADrAHwNW5CZAAAAABJRU5ErkJggg==";

    private static float Timeout => (float)E2EAppHostFixture.AssertionTimeout.TotalMilliseconds;

    [Fact]
    public async Task SellerManagesImages_AndListingDetailAndPosModalRenderThemInOrder()
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var barcode = $"IMG{suffix}";
        var productName = $"E2E Imágenes {suffix}";
        var redPng = Convert.FromBase64String(RedPngBase64);
        var bluePng = Convert.FromBase64String(BluePngBase64);
        var greenPng = Convert.FromBase64String(GreenPngBase64);

        await ConfigureApiBaseUrlAsync();
        Page.SetDefaultTimeout(Timeout);
        await HardLoadAuthenticatedPageAsync("/inventory/products");

        var addProductButton = Page.GetByRole(AriaRole.Button, new() { Name = "Agregar producto" });
        await Expect(addProductButton).ToBeVisibleAsync(new() { Timeout = Timeout });
        await addProductButton.ClickAsync();

        var addNewButton = Page.GetByRole(
            AriaRole.Button, new() { Name = "¿Producto no encontrado? Agregar nuevo" });
        await Expect(addNewButton).ToBeVisibleAsync(new() { Timeout = Timeout });
        await addNewButton.ClickAsync();

        var form = Page.GetByTestId("product-form-backdrop");
        await Expect(form).ToBeVisibleAsync(new() { Timeout = Timeout });

        await Page.Locator("#pfm-barcode").FillAsync(barcode);
        await Page.Locator("#pfm-name").FillAsync(productName);
        await Page.Locator("#pfm-price").FillAsync("12.50");
        await Page.Locator("#pfm-category").SelectOptionAsync(new SelectOptionValue { Index = 1 });

        await Expect(Page.Locator("label[for='pfm-images']")).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("pfm-images-input")).ToHaveCountAsync(1);

        await Page.Locator("#pfm-images").SetInputFilesAsync(new FilePayload[]
        {
            new() { Name = "roja.png", MimeType = "image/png", Buffer = redPng },
            new() { Name = "azul.png", MimeType = "image/png", Buffer = bluePng },
        });

        await Expect(Page.GetByTestId("pfm-image-0")).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("pfm-image-1")).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("pfm-image-2")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("pfm-image-primary-badge")).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("pfm-images-empty")).ToBeHiddenAsync(new() { Timeout = Timeout });
        await WaitForImageLoadedAsync("[data-testid='pfm-image-0'] img");
        await WaitForImageLoadedAsync("[data-testid='pfm-image-1'] img");
        Assert.Equal(
            $"data:image/png;base64,{RedPngBase64}",
            await Page.Locator("[data-testid='pfm-image-0'] img").GetAttributeAsync("src"));
        Assert.Equal(
            $"data:image/png;base64,{BluePngBase64}",
            await Page.Locator("[data-testid='pfm-image-1'] img").GetAttributeAsync("src"));

        var createResponseTask = Page.WaitForResponseAsync(
            response => response.Request.Method == "POST"
                && new Uri(response.Url).AbsolutePath == "/api/products",
            new() { Timeout = Timeout });
        await form.Locator("button[type='submit']").ClickAsync();
        var createResponse = await createResponseTask;

        Assert.Equal(201, createResponse.Status);
        var created = await ReadJsonAsync(createResponse);
        var productId = created.GetProperty("id").GetGuid();
        var createdImages = ReadImages(created);
        Assert.Equal(2, createdImages.Count);
        Assert.NotEqual(createdImages[0].Id, createdImages[1].Id);
        Assert.Contains("/api/product-images/", createdImages[0].Url);

        var createRequest = TryReadRequestJson(createResponse.Request);
        Assert.NotNull(createRequest);
        var requestImages = createRequest.Value.GetProperty("images");
        Assert.Equal(2, requestImages.GetArrayLength());
        Assert.Equal("image/png", requestImages[0].GetProperty("contentType").GetString());
        Assert.Equal(RedPngBase64, requestImages[0].GetProperty("dataBase64").GetString());
        Assert.Equal("image/png", requestImages[1].GetProperty("contentType").GetString());
        Assert.Equal(BluePngBase64, requestImages[1].GetProperty("dataBase64").GetString());

        await Expect(form).ToBeHiddenAsync(new() { Timeout = Timeout });

        var inventorySearch = Page.GetByPlaceholder("Buscar por nombre o código...");
        await inventorySearch.FillAsync(barcode);

        var productRow = Page.Locator("table tbody tr").Filter(new() { HasText = productName });
        await Expect(productRow).ToBeVisibleAsync(new() { Timeout = Timeout });
        await productRow.Locator("button[title='Editar producto']").ClickAsync();
        await Expect(form).ToBeVisibleAsync(new() { Timeout = Timeout });

        await Expect(Page.GetByTestId("pfm-image-0")).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("pfm-image-1")).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("pfm-image-primary-badge")).ToBeVisibleAsync(new() { Timeout = Timeout });

        var apiBase = Fixture.ApiClient.BaseAddress!;
        Assert.Equal(
            ResolveApiUrl(apiBase, createdImages[0].Url),
            await Page.Locator("[data-testid='pfm-image-0'] img").GetAttributeAsync("src"));
        Assert.Equal(
            ResolveApiUrl(apiBase, createdImages[1].Url),
            await Page.Locator("[data-testid='pfm-image-1'] img").GetAttributeAsync("src"));

        await Page.Locator("#pfm-images").SetInputFilesAsync(new FilePayload[]
        {
            new() { Name = "verde.png", MimeType = "image/png", Buffer = greenPng },
        });
        await Expect(Page.GetByTestId("pfm-image-2")).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Page.GetByTestId("pfm-image-make-primary-2").ClickAsync();
        await Expect(Page.GetByTestId("pfm-image-primary-badge")).ToBeVisibleAsync(new() { Timeout = Timeout });
        Assert.Equal(
            $"data:image/png;base64,{GreenPngBase64}",
            await Page.Locator("[data-testid='pfm-image-0'] img").GetAttributeAsync("src"));

        var updateResponseTask = Page.WaitForResponseAsync(
            response => response.Request.Method == "PUT"
                && new Uri(response.Url).AbsolutePath == $"/api/products/{productId}",
            new() { Timeout = Timeout });
        await form.Locator("button[type='submit']").ClickAsync();
        var updateResponse = await updateResponseTask;
        Assert.Equal(200, updateResponse.Status);
        var updated = await ReadJsonAsync(updateResponse);
        var updatedImages = ReadImages(updated);
        Assert.Equal(3, updatedImages.Count);
        Assert.Equal(createdImages[0].Id, updatedImages[1].Id);
        Assert.Equal(createdImages[1].Id, updatedImages[2].Id);
        Assert.DoesNotContain(updatedImages[0].Id, new[] { createdImages[0].Id, createdImages[1].Id });

        var updateRequest = TryReadRequestJson(updateResponse.Request);
        Assert.NotNull(updateRequest);
        var updateRequestImages = updateRequest.Value.GetProperty("images");
        Assert.Equal(3, updateRequestImages.GetArrayLength());
        Assert.Equal(GreenPngBase64, updateRequestImages[0].GetProperty("dataBase64").GetString());
        Assert.Equal(createdImages[0].Id, updateRequestImages[1].GetProperty("id").GetGuid());
        Assert.Equal(createdImages[1].Id, updateRequestImages[2].GetProperty("id").GetGuid());

        await Expect(form).ToBeHiddenAsync(new() { Timeout = Timeout });

        await SetStoreInventoryStockAsync(productId, 10m);

        await WaitForStorefrontProductAsync(productId, productName);

        var primaryImageUrl = ResolveApiUrl(apiBase, updatedImages[0].Url);
        var secondImageUrl = ResolveApiUrl(apiBase, updatedImages[1].Url);
        var thirdImageUrl = ResolveApiUrl(apiBase, updatedImages[2].Url);

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}");
        await WaitForBlazorInteractiveAsync();

        var storefrontSearch = Page.GetByTestId("storefront-search");
        await Expect(storefrontSearch).ToBeVisibleAsync(new() { Timeout = Timeout });
        var storefrontSearchResponseTask = Page.WaitForResponseAsync(
            response => new Uri(response.Url).AbsolutePath == "/api/storefront/products"
                && response.Url.Contains("search="),
            new() { Timeout = Timeout });
        await storefrontSearch.FillAsync(productName);
        Assert.Equal(200, (await storefrontSearchResponseTask).Status);

        var card = Page.Locator("article[data-testid^='storefront-product-']")
            .Filter(new() { HasText = productName });
        await Expect(card).ToBeVisibleAsync(new() { Timeout = Timeout });

        var listingImage = card.Locator($"img[data-testid='storefront-product-image-{productId}']");
        await Expect(listingImage).ToHaveCountAsync(1, new() { Timeout = Timeout });
        await Expect(listingImage).ToHaveAttributeAsync("src", primaryImageUrl, new() { Timeout = Timeout });
        Assert.Equal(productName, await listingImage.GetAttributeAsync("alt"));
        var listingLoading = await listingImage.GetAttributeAsync("loading");
        var listingFetchPriority = await listingImage.GetAttributeAsync("fetchpriority");
        Assert.Equal(listingLoading == "eager" ? "high" : null, listingFetchPriority);
        await listingImage.ScrollIntoViewIfNeededAsync();
        await WaitForImageLoadedAsync($"[data-testid='storefront-product-image-{productId}']");
        Assert.True(
            await listingImage.EvaluateAsync<int>("img => img.naturalWidth") > 0,
            "The storefront listing image never decoded in the browser.");

        await AssertAnonymousImageAsync(primaryImageUrl, greenPng);
        await AssertAnonymousImageAsync(secondImageUrl, redPng);
        await AssertAnonymousImageAsync(thirdImageUrl, bluePng);
        using (var missing = await Fixture.ApiClient.GetAsync(
            new Uri(apiBase, $"/api/product-images/{Guid.NewGuid()}")))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        await Page.Locator($"a[data-testid='storefront-product-link-{productId}']").ClickAsync();
        await Page.WaitForURLAsync($"**/product/{productId}**", new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("product-detail-name")).ToHaveTextAsync(productName, new() { Timeout = Timeout });

        var carousel = Page.GetByTestId("product-carousel");
        await Expect(carousel).ToBeVisibleAsync(new() { Timeout = Timeout });
        var carouselImage = Page.GetByTestId("product-carousel-image");
        await Expect(carouselImage).ToBeVisibleAsync(new() { Timeout = Timeout });
        var carouselCounter = Page.GetByTestId("product-carousel-counter");
        var carouselNext = Page.GetByTestId("product-carousel-next");

        await Expect(carouselImage).ToHaveAttributeAsync("src", primaryImageUrl, new() { Timeout = Timeout });
        await WaitForImageLoadedAsync("[data-testid='product-carousel-image']");
        await Expect(carouselCounter).ToHaveTextAsync("1 / 3", new() { Timeout = Timeout });
        Assert.Equal($"{productName} — imagen 1 de 3", await carouselImage.GetAttributeAsync("alt"));
        await Expect(Page.GetByTestId("product-carousel-prev")).ToBeDisabledAsync(new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("product-carousel-thumb-0")).ToHaveAttributeAsync(
            "aria-current", "true", new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("product-carousel-thumb-2")).ToHaveCountAsync(1);

        await carouselNext.ClickAsync();
        await Expect(carouselImage).ToHaveAttributeAsync("src", secondImageUrl, new() { Timeout = Timeout });
        await Expect(carouselCounter).ToHaveTextAsync("2 / 3", new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("product-carousel-prev")).ToBeEnabledAsync(new() { Timeout = Timeout });

        await Page.GetByTestId("product-carousel-thumb-2").ClickAsync();
        await Expect(carouselImage).ToHaveAttributeAsync("src", thirdImageUrl, new() { Timeout = Timeout });
        await Expect(carouselCounter).ToHaveTextAsync("3 / 3", new() { Timeout = Timeout });
        await Expect(carouselNext).ToBeDisabledAsync(new() { Timeout = Timeout });

        await Page.GetByTestId("product-carousel-thumb-0").ClickAsync();
        await Expect(carouselImage).ToHaveAttributeAsync("src", primaryImageUrl, new() { Timeout = Timeout });
        await Expect(carouselCounter).ToHaveTextAsync("1 / 3", new() { Timeout = Timeout });

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/pos");
        await WaitForBlazorInteractiveAsync();
        await Expect(Page.Locator("#pos-cart")).ToBeVisibleAsync(new() { Timeout = Timeout });

        var posSearch = Page.Locator("#pos-product-search");
        await posSearch.ClickAsync();
        var posSearchResponseTask = Page.WaitForResponseAsync(
            response => new Uri(response.Url).AbsolutePath == "/api/products"
                && response.Url.Contains("search="),
            new() { Timeout = Timeout });
        await posSearch.FillAsync(productName);
        Assert.Equal(200, (await posSearchResponseTask).Status);

        var posResult = Page.Locator("button[data-testid^='product-result-']")
            .Filter(new() { HasText = productName });
        await Expect(posResult).ToBeVisibleAsync(new() { Timeout = Timeout });
        await posResult.ClickAsync();

        var posModal = Page.GetByTestId("pos-item-modal-backdrop");
        await Expect(posModal).ToBeVisibleAsync(new() { Timeout = Timeout });

        var posCarouselImage = Page.Locator(
            "[data-testid='pos-item-modal-backdrop'] [data-testid='product-carousel-image']:visible");
        var posCarouselCounter = Page.Locator(
            "[data-testid='pos-item-modal-backdrop'] [data-testid='product-carousel-counter']:visible");
        var posCarouselNext = Page.Locator(
            "[data-testid='pos-item-modal-backdrop'] [data-testid='product-carousel-next']:visible");
        var quantityInput = Page.Locator("#pos-add-item-quantity");

        await Expect(posCarouselImage).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(posCarouselImage).ToHaveAttributeAsync("src", primaryImageUrl, new() { Timeout = Timeout });
        await WaitForVisibleCarouselImageLoadedAsync("[data-testid='pos-item-modal-backdrop']");
        await Expect(posCarouselCounter).ToHaveTextAsync("1 / 3", new() { Timeout = Timeout });
        await Expect(quantityInput).ToHaveValueAsync("1", new() { Timeout = Timeout });

        await posCarouselNext.ClickAsync();
        await Expect(posCarouselImage).ToHaveAttributeAsync("src", secondImageUrl, new() { Timeout = Timeout });
        await Expect(posCarouselCounter).ToHaveTextAsync("2 / 3", new() { Timeout = Timeout });
        await Expect(quantityInput).ToHaveValueAsync("1", new() { Timeout = Timeout });

        await Page.GetByTestId("pos-item-modal-cancel").ClickAsync();
        await Expect(posModal).ToBeHiddenAsync(new() { Timeout = Timeout });
    }

    [Fact]
    public async Task ProductsWithoutImages_KeepTheirPlaceholdersOnEverySurface()
    {
        await ConfigureApiBaseUrlAsync();
        Page.SetDefaultTimeout(Timeout);
        await SignInViaApiAsync();

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + $"/storefront/{StoreSubdomain}");
        await WaitForBlazorInteractiveAsync();

        var storefrontSearch = Page.GetByTestId("storefront-search");
        await Expect(storefrontSearch).ToBeVisibleAsync(new() { Timeout = Timeout });
        var storefrontSearchResponseTask = Page.WaitForResponseAsync(
            response => new Uri(response.Url).AbsolutePath == "/api/storefront/products"
                && response.Url.Contains("search="),
            new() { Timeout = Timeout });
        await storefrontSearch.FillAsync(SeededProductName);
        Assert.Equal(200, (await storefrontSearchResponseTask).Status);

        var card = Page.Locator("article[data-testid^='storefront-product-']")
            .Filter(new() { HasText = SeededProductName });
        await Expect(card).ToBeVisibleAsync(new() { Timeout = Timeout });

        var cardTestId = await card.GetAttributeAsync("data-testid");
        Assert.NotNull(cardTestId);
        var productId = cardTestId!["storefront-product-".Length..];

        await Expect(card.Locator("img[data-testid^='storefront-product-image-']"))
            .ToHaveCountAsync(0, new() { Timeout = Timeout });
        var mediaBlock = card.Locator($"div[data-testid='storefront-product-media-{productId}']");
        await Expect(mediaBlock).ToBeVisibleAsync(new() { Timeout = Timeout });
        Assert.False(
            string.IsNullOrWhiteSpace((await mediaBlock.InnerTextAsync()).Trim()),
            "The image-less storefront card did not render its emoji placeholder.");

        await Page.Locator($"a[data-testid='storefront-product-link-{productId}']").ClickAsync();
        await Page.WaitForURLAsync($"**/product/{productId}**", new() { Timeout = Timeout });
        await Expect(Page.GetByTestId("product-detail-name"))
            .ToHaveTextAsync(SeededProductName, new() { Timeout = Timeout });

        var fallbackCarousel = Page.GetByTestId("product-carousel");
        await Expect(fallbackCarousel).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(fallbackCarousel.Locator("[data-testid='product-carousel-image']"))
            .ToHaveCountAsync(0, new() { Timeout = Timeout });
        await Expect(fallbackCarousel.Locator("[data-testid='product-carousel-next']"))
            .ToHaveCountAsync(0, new() { Timeout = Timeout });
        await Expect(fallbackCarousel.Locator("[data-testid='product-carousel-thumb-0']"))
            .ToHaveCountAsync(0, new() { Timeout = Timeout });
        Assert.False(
            string.IsNullOrWhiteSpace((await fallbackCarousel.InnerTextAsync()).Trim()),
            "The image-less product detail did not render its emoji fallback.");

        await Page.GotoAsync(PosBaseUrl.TrimEnd('/') + "/pos");
        await WaitForBlazorInteractiveAsync();
        await Expect(Page.Locator("#pos-cart")).ToBeVisibleAsync(new() { Timeout = Timeout });

        var posSearch = Page.Locator("#pos-product-search");
        await posSearch.ClickAsync();
        var posSearchResponseTask = Page.WaitForResponseAsync(
            response => new Uri(response.Url).AbsolutePath == "/api/products"
                && response.Url.Contains("search="),
            new() { Timeout = Timeout });
        await posSearch.FillAsync(SeededProductName);
        Assert.Equal(200, (await posSearchResponseTask).Status);

        var posResult = Page.Locator("button[data-testid^='product-result-']")
            .Filter(new() { HasText = SeededProductName });
        await Expect(posResult).ToBeVisibleAsync(new() { Timeout = Timeout });
        await posResult.ClickAsync();

        var posModal = Page.GetByTestId("pos-item-modal-backdrop");
        await Expect(posModal).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Expect(posModal.Locator("[data-testid='product-carousel-image']"))
            .ToHaveCountAsync(0, new() { Timeout = Timeout });
        var posFallback = Page.Locator(
            "[data-testid='pos-item-modal-backdrop'] [data-testid='product-carousel']:visible");
        await Expect(posFallback).ToHaveCountAsync(1, new() { Timeout = Timeout });
        await Expect(posFallback).ToContainTextAsync("L", new() { Timeout = Timeout });
    }


    private sealed record ImageRef(Guid Id, string Url);

    private static List<ImageRef> ReadImages(JsonElement productJson)
    {
        var images = productJson.GetProperty("images");
        var result = new List<ImageRef>();
        foreach (var image in images.EnumerateArray())
        {
            result.Add(new ImageRef(
                image.GetProperty("id").GetGuid(),
                image.GetProperty("url").GetString()!));
        }

        return result;
    }

    private static async Task<JsonElement> ReadJsonAsync(IResponse response)
    {
        var json = await response.JsonAsync();
        Assert.NotNull(json);
        return json!.Value;
    }

    private static JsonElement? TryReadRequestJson(IRequest request)
    {
        string? body;
        try
        {
            body = request.PostData;
        }
        catch (PlaywrightException)
        {
            return null;
        }

        if (string.IsNullOrEmpty(body) && request.PostDataBuffer is { } buffer)
        {
            body = Encoding.UTF8.GetString(buffer);
        }

        if (string.IsNullOrEmpty(body))
        {
            return null;
        }

        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    private static string ResolveApiUrl(Uri apiBase, string apiRelativeUrl) =>
        new Uri(apiBase, apiRelativeUrl).ToString();

    private async Task AssertAnonymousImageAsync(string absoluteImageUrl, byte[] expectedBytes)
    {
        using var response = await Fixture.ApiClient.GetAsync(new Uri(absoluteImageUrl));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.True(
            response.Headers.TryGetValues("X-Content-Type-Options", out var nosniff)
                && nosniff.Contains("nosniff", StringComparer.OrdinalIgnoreCase),
            "The image response is missing X-Content-Type-Options: nosniff.");
        Assert.NotNull(response.Headers.CacheControl);
        Assert.True(
            response.Headers.CacheControl!.MaxAge >= TimeSpan.FromDays(300),
            $"Expected long-lived image cacheability, got {response.Headers.CacheControl}.");
        Assert.Equal(expectedBytes, await response.Content.ReadAsByteArrayAsync());
    }

    private async Task SetStoreInventoryStockAsync(Guid productId, decimal stock)
    {
        var accessToken = await LoginForAccessTokenAsync();
        var storeId = StoreIdFromAccessToken(accessToken);
        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            $"/api/stores/{storeId}/inventory/{productId}")
        {
            Content = JsonContent.Create(new { stock, minStock = 0 }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("X-Forwarded-For", RateLimitPartitionIp);
        using var response = await Fixture.ApiClient.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(
            response.IsSuccessStatusCode,
            $"PUT /api/stores/{storeId}/inventory/{productId} failed with " +
            $"{(int)response.StatusCode}: {body}");
    }

    private async Task<string> LoginForAccessTokenAsync()
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new { username = "admin", password = "admin123" }),
            };
            request.Headers.Add("X-Forwarded-For", RateLimitPartitionIp);
            using var response = await Fixture.ApiClient.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                var login = await response.Content.ReadFromJsonAsync<LoginResponseDto>();
                return login?.AccessToken
                    ?? throw new InvalidOperationException("API login response lacked an access token.");
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < 5)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta
                    ?? (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow)
                    ?? TimeSpan.FromSeconds(15);
                await Task.Delay(retryAfter);
                continue;
            }

            var body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"API login failed with {(int)response.StatusCode}: {body}");
        }
    }

    private static Guid StoreIdFromAccessToken(string accessToken)
    {
        var parts = accessToken.Split('.');
        if (parts.Length < 2)
        {
            throw new InvalidOperationException("Access token is not a JWT.");
        }

        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
        var storeIdClaim = document.RootElement.TryGetProperty("StoreId", out var storeId)
            ? storeId.GetString()
            : document.RootElement.TryGetProperty("storeId", out var lowerCaseStoreId)
                ? lowerCaseStoreId.GetString()
                : null;
        return Guid.TryParse(storeIdClaim, out var parsed)
            ? parsed
            : throw new InvalidOperationException("Access token has no StoreId claim.");
    }

    private sealed record LoginResponseDto(string AccessToken, string RefreshToken);

    private async Task WaitForStorefrontProductAsync(Guid productId, string productName)
    {
        var searchPath =
            $"/api/storefront/products?subdomain={Uri.EscapeDataString(StoreSubdomain)}" +
            $"&search={Uri.EscapeDataString(productName)}&page=1&pageSize=24";
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        string? lastSearchBody = null;
        var lastSearchStatus = 0;
        while (DateTime.UtcNow < deadline)
        {
            using (var response = await Fixture.ApiClient.GetAsync(searchPath))
            {
                lastSearchStatus = (int)response.StatusCode;
                lastSearchBody = await response.Content.ReadAsStringAsync();
                if (response.IsSuccessStatusCode
                    && lastSearchBody.Contains(productId.ToString(), StringComparison.Ordinal))
                {
                    return;
                }
            }

            await Task.Delay(500);
        }

        using var detail = await Fixture.ApiClient.GetAsync(
            $"/api/storefront/products/{productId}?subdomain={Uri.EscapeDataString(StoreSubdomain)}");
        var detailBody = await detail.Content.ReadAsStringAsync();
        throw new InvalidOperationException(
            $"The created product was never served by the storefront listing (waited 60s). " +
            $"productId={productId}; last search status={lastSearchStatus}; " +
            $"last search body={Truncate(lastSearchBody)}; " +
            $"detail status={(int)detail.StatusCode}; detail body={Truncate(detailBody)}");
    }

    private static string Truncate(string? value) =>
        value is null ? "<null>" : value.Length <= 800 ? value : value[..800] + "...";

    private async Task WaitForImageLoadedAsync(string cssSelector)
    {
        await Page.WaitForFunctionAsync(
            """
            (selector) => {
                const img = document.querySelector(selector);
                return !!img && img.complete && img.naturalWidth > 0;
            }
            """,
            cssSelector,
            new() { Timeout = Timeout });
    }

    private async Task WaitForVisibleCarouselImageLoadedAsync(string scopeSelector)
    {
        await Page.WaitForFunctionAsync(
            """
            (scope) => {
                const root = document.querySelector(scope);
                if (!root) return false;
                return Array.from(root.querySelectorAll("[data-testid='product-carousel-image']"))
                    .some(img => img.offsetParent !== null && img.complete && img.naturalWidth > 0);
            }
            """,
            scopeSelector,
            new() { Timeout = Timeout });
    }
}
