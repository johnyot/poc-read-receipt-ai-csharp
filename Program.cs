using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Google.Apis.Auth.OAuth2;

const string DefaultLocation = "us-central1";
const string ModelName = "gemini-2.5-flash";
const string OutputDirectory = "output";

var cliArgs = ParseArgs(args);

if (!File.Exists(cliArgs.CredentialsPath))
{
    throw new ArgumentException($"Credentials file not found: {cliArgs.CredentialsPath}");
}

if (!File.Exists(cliArgs.ImagePath))
{
    throw new ArgumentException($"Image file not found: {cliArgs.ImagePath}");
}

var credentialsAbsolutePath = Path.GetFullPath(cliArgs.CredentialsPath);
Environment.SetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS", credentialsAbsolutePath);

var imageAbsolutePath = Path.GetFullPath(cliArgs.ImagePath);
var imageBytes = await File.ReadAllBytesAsync(imageAbsolutePath);
var mimeType = ResolveMimeType(imageAbsolutePath);

var accessToken = await GetAccessTokenAsync(credentialsAbsolutePath);
var prompt = """
             You are an information extraction engine.
             Extract data from the provided Thai receipt image.

             Return ONLY a raw JSON string.
             Do NOT wrap the response in markdown.
             Do NOT use triple backticks.
             Do NOT include explanations.

             JSON schema:
             {
               "storeName": "String",
               "receiptNumber": "String",
               "date": "String",
               "totalAmount": 0.0,
               "lineItems": [
                 {
                   "productName": "String",
                   "productCode": "String",
                   "quantity": 0,
                   "productPrice": 0.0
                 }
               ]
             }

             Rules:
             - Use null for missing scalar values.
             - Use an empty array [] if no line items are detected.
             - Keep keys exactly as specified.
             """;

var responseJson = await CallGeminiAsync(
    cliArgs.ProjectId,
    cliArgs.Location,
    accessToken,
    prompt,
    Convert.ToBase64String(imageBytes),
    mimeType);

PrintTokenUsage(responseJson);

var rawJson = ExtractModelText(responseJson).Trim();
ReceiptData? receiptData = null;

try
{
    receiptData = JsonSerializer.Deserialize<ReceiptData>(rawJson, new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true
    });
}
catch
{
    // Keep receiptData as null and continue exporting raw response.
}

PrintReceiptData(receiptData, rawJson);
await ExportResultAsTextFile(receiptData, rawJson);

return;

static CliArgs ParseArgs(string[] args)
{
    var projectId = GetArgValue(args, "projectId");
    var location = GetArgValue(args, "location");
    var imagePath = GetArgValue(args, "imagePath");
    var credentialsPath = GetArgValue(args, "credentialsPath");

    if (string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(imagePath) || string.IsNullOrWhiteSpace(credentialsPath))
    {
        throw new ArgumentException(
            """
            Missing required arguments.
            Usage:
            dotnet run -- --projectId=<PROJECT_ID> [--location=us-central1] --imagePath=<LOCAL_IMAGE_PATH> --credentialsPath=<SERVICE_ACCOUNT_JSON_PATH>
            """);
    }

    return new CliArgs(
        projectId,
        string.IsNullOrWhiteSpace(location) ? DefaultLocation : location,
        imagePath,
        credentialsPath);
}

static string? GetArgValue(string[] args, string name)
{
    var prefix = $"--{name}=";
    foreach (var arg in args)
    {
        if (arg.StartsWith(prefix, StringComparison.Ordinal))
        {
            return arg[prefix.Length..];
        }
    }

    return null;
}

static string ResolveMimeType(string imagePath)
{
    var extension = Path.GetExtension(imagePath).ToLowerInvariant();
    return extension switch
    {
        ".png" => "image/png",
        ".jpg" => "image/jpeg",
        ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => throw new ArgumentException("Unsupported image type. Use .jpg, .jpeg, .png, or .webp")
    };
}

static async Task<string> GetAccessTokenAsync(string credentialsPath)
{
    var credential = GoogleCredential
        .FromFile(credentialsPath)
        .CreateScoped("https://www.googleapis.com/auth/cloud-platform");

    var token = await credential.UnderlyingCredential.GetAccessTokenForRequestAsync();
    if (string.IsNullOrWhiteSpace(token))
    {
        throw new InvalidOperationException("Could not acquire Google Cloud access token from credentials.");
    }

    return token;
}

static async Task<string> CallGeminiAsync(
    string projectId,
    string location,
    string accessToken,
    string prompt,
    string imageBase64,
    string mimeType)
{
    var endpoint =
        $"https://{location}-aiplatform.googleapis.com/v1/projects/{projectId}/locations/{location}/publishers/google/models/{ModelName}:generateContent";

    var requestBody = new
    {
        contents = new[]
        {
            new
            {
                role = "user",
                parts = new object[]
                {
                    new { text = prompt },
                    new
                    {
                        inlineData = new
                        {
                            mimeType,
                            data = imageBase64
                        }
                    }
                }
            }
        }
    };

    var payload = JsonSerializer.Serialize(requestBody);

    using var httpClient = new HttpClient();
    using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
    {
        Content = new StringContent(payload, Encoding.UTF8, "application/json")
    };

    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

    using var response = await httpClient.SendAsync(request);
    var content = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode)
    {
        throw new InvalidOperationException(
            $"Vertex AI request failed ({(int)response.StatusCode} {response.ReasonPhrase}): {content}");
    }

    return content;
}

static string ExtractModelText(string responseJson)
{
    using var document = JsonDocument.Parse(responseJson);
    var root = document.RootElement;

    if (!root.TryGetProperty("candidates", out var candidates) || candidates.ValueKind != JsonValueKind.Array)
    {
        throw new InvalidOperationException("Gemini response does not contain candidates.");
    }

    foreach (var candidate in candidates.EnumerateArray())
    {
        if (!candidate.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Object)
        {
            continue;
        }

        if (!content.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array)
        {
            continue;
        }

        foreach (var part in parts.EnumerateArray())
        {
            if (part.TryGetProperty("text", out var textElement))
            {
                var text = textElement.GetString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }
        }
    }

    throw new InvalidOperationException("Could not find text output in Gemini response candidates.");
}

static void PrintTokenUsage(string responseJson)
{
    using var document = JsonDocument.Parse(responseJson);
    if (!document.RootElement.TryGetProperty("usageMetadata", out var usageMetadata) || usageMetadata.ValueKind != JsonValueKind.Object)
    {
        Console.WriteLine("Usage metadata was not returned by the model response.");
        return;
    }

    var promptTokens = usageMetadata.TryGetProperty("promptTokenCount", out var prompt) ? prompt.GetInt32() : 0;
    var candidateTokens = usageMetadata.TryGetProperty("candidatesTokenCount", out var candidates) ? candidates.GetInt32() : 0;
    var totalTokens = usageMetadata.TryGetProperty("totalTokenCount", out var total) ? total.GetInt32() : 0;

    Console.WriteLine("=== Token Usage ===");
    Console.WriteLine($"Input (Prompt) Tokens: {promptTokens}");
    Console.WriteLine($"Output (Candidates) Tokens: {candidateTokens}");
    Console.WriteLine($"Total Tokens: {totalTokens}");
}

static void PrintReceiptData(ReceiptData? receiptData, string rawJson)
{
    if (receiptData is null)
    {
        Console.WriteLine("Model response was not valid JSON for ReceiptData.");
        Console.WriteLine("Raw response:");
        Console.WriteLine(rawJson);
        return;
    }

    Console.WriteLine("==== Extracted Receipt Data ====");
    Console.WriteLine($"Store Name    : {receiptData.StoreName}");
    Console.WriteLine($"Receipt Number: {receiptData.ReceiptNumber}");
    Console.WriteLine($"Date          : {receiptData.Date}");
    Console.WriteLine($"Total Amount  : {receiptData.TotalAmount}");

    var items = receiptData.LineItems ?? new List<LineItem>();
    Console.WriteLine($"Line Items    : {items.Count}");

    for (var i = 0; i < items.Count; i++)
    {
        var item = items[i];
        Console.WriteLine($"  [{i + 1}]");
        Console.WriteLine($"    Product Name : {item.ProductName}");
        Console.WriteLine($"    Product Code : {item.ProductCode}");
        Console.WriteLine($"    Quantity     : {item.Quantity}");
        Console.WriteLine($"    Product Price: {item.ProductPrice}");
    }

    Console.WriteLine();
    Console.WriteLine("Parsed JSON (pretty):");
    Console.WriteLine(JsonSerializer.Serialize(receiptData, new JsonSerializerOptions { WriteIndented = true }));
}

static async Task ExportResultAsTextFile(ReceiptData? receiptData, string rawJson)
{
    var storeName = !string.IsNullOrWhiteSpace(receiptData?.StoreName) ? receiptData.StoreName! : "UNKNOWN_STORE";
    var receiptNo = !string.IsNullOrWhiteSpace(receiptData?.ReceiptNumber) ? receiptData.ReceiptNumber! : "UNKNOWN_RECEIPT";
    var dateTime = DateTime.Now.ToString("yyyyMMddHHmmss");

    Directory.CreateDirectory(OutputDirectory);
    var fileName = $"{SanitizeFileNamePart(storeName)}_{dateTime}_{SanitizeFileNamePart(receiptNo)}.txt";
    var outputPath = Path.Combine(OutputDirectory, fileName);

    var builder = new StringBuilder();
    builder.AppendLine("==== Extracted Receipt Data ====");

    if (receiptData is null)
    {
        builder.AppendLine("Model response was not valid JSON for ReceiptData.");
        builder.AppendLine("Raw response:");
        builder.AppendLine(rawJson);
    }
    else
    {
        builder.AppendLine($"Store Name    : {receiptData.StoreName}");
        builder.AppendLine($"Receipt Number: {receiptData.ReceiptNumber}");
        builder.AppendLine($"Date          : {receiptData.Date}");
        builder.AppendLine($"Total Amount  : {receiptData.TotalAmount}");

        var items = receiptData.LineItems ?? new List<LineItem>();
        builder.AppendLine($"Line Items    : {items.Count}");
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            builder.AppendLine($"  [{i + 1}]");
            builder.AppendLine($"    Product Name : {item.ProductName}");
            builder.AppendLine($"    Product Code : {item.ProductCode}");
            builder.AppendLine($"    Quantity     : {item.Quantity}");
            builder.AppendLine($"    Product Price: {item.ProductPrice}");
        }

        builder.AppendLine();
        builder.AppendLine("Parsed JSON (pretty):");
        builder.AppendLine(JsonSerializer.Serialize(receiptData, new JsonSerializerOptions { WriteIndented = true }));
    }

    await File.WriteAllTextAsync(outputPath, builder.ToString(), Encoding.UTF8);
    Console.WriteLine($"Exported result file: {Path.GetFullPath(outputPath)}");
}

static string SanitizeFileNamePart(string value)
{
    var invalidChars = Path.GetInvalidFileNameChars();
    var normalized = new string(value.Select(ch => invalidChars.Contains(ch) ? '_' : ch).ToArray()).Trim();
    return string.IsNullOrWhiteSpace(normalized) ? "UNKNOWN" : normalized;
}

internal sealed record CliArgs(string ProjectId, string Location, string ImagePath, string CredentialsPath);

internal sealed class ReceiptData
{
    public string? StoreName { get; set; }
    public string? ReceiptNumber { get; set; }
    public string? Date { get; set; }
    public decimal? TotalAmount { get; set; }
    public List<LineItem>? LineItems { get; set; }
}

internal sealed class LineItem
{
    public string? ProductName { get; set; }
    public string? ProductCode { get; set; }
    public int? Quantity { get; set; }
    public decimal? ProductPrice { get; set; }
}