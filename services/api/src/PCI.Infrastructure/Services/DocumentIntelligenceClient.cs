using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace PCI.Infrastructure.Services;

public class DocumentIntelligenceOptions
{
    public const string SectionName = "DocumentIntelligence";
    public string BaseUrl { get; set; } = "http://localhost:8000";
    public int TimeoutSeconds { get; set; } = 120;
}

public class InternalAuthOptions
{
    public const string SectionName = "InternalAuth";
    public string SharedSecret { get; set; } = "DEV_ONLY_INTERNAL_HMAC_SECRET_KEY_654321";
}

public record PyTextExtractRequest(
    [property: JsonPropertyName("document_version_id")] string DocumentVersionId,
    [property: JsonPropertyName("file_name")] string FileName,
    [property: JsonPropertyName("expected_sha256")] string ExpectedSha256,
    [property: JsonPropertyName("content_base64")] string ContentBase64);

public record PyExtractedPage(
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("extraction_method")] string ExtractionMethod,
    [property: JsonPropertyName("ocr_confidence")] double? OcrConfidence,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("layout_metadata")] JsonElement? LayoutMetadata,
    [property: JsonPropertyName("warnings")] List<string> Warnings);

public record PyTextExtractResponse(
    [property: JsonPropertyName("document_version_id")] string DocumentVersionId,
    [property: JsonPropertyName("detected_file_type")] string DetectedFileType,
    [property: JsonPropertyName("page_count")] int PageCount,
    [property: JsonPropertyName("ocr_pages_count")] int OcrPagesCount,
    [property: JsonPropertyName("pages")] List<PyExtractedPage> Pages,
    [property: JsonPropertyName("warnings")] List<string> Warnings);

public record PyPageTextInput(
    [property: JsonPropertyName("page_number")] int PageNumber,
    [property: JsonPropertyName("text")] string Text);

public record PyAiExtractRequest(
    [property: JsonPropertyName("document_id")] string DocumentId,
    [property: JsonPropertyName("document_version_id")] string DocumentVersionId,
    [property: JsonPropertyName("document_title")] string DocumentTitle,
    [property: JsonPropertyName("document_category")] string DocumentCategory,
    [property: JsonPropertyName("pages")] List<PyPageTextInput> Pages,
    [property: JsonPropertyName("prompt_version")] string PromptVersion,
    [property: JsonPropertyName("system_prompt")] string? SystemPrompt,
    [property: JsonPropertyName("llm_base_url")] string? LlmBaseUrl,
    [property: JsonPropertyName("llm_api_key")] string? LlmApiKey,
    [property: JsonPropertyName("llm_model")] string? LlmModel);

public record PyRequirementCandidate(
    [property: JsonPropertyName("requirement_title")] string RequirementTitle,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("responsible_role")] string? ResponsibleRole,
    [property: JsonPropertyName("deadline")] string? Deadline,
    [property: JsonPropertyName("frequency")] string? Frequency,
    [property: JsonPropertyName("evidence_required")] List<string> EvidenceRequired,
    [property: JsonPropertyName("source_document_id")] string SourceDocumentId,
    [property: JsonPropertyName("page_number")] int? PageNumber,
    [property: JsonPropertyName("clause_reference")] string? ClauseReference,
    [property: JsonPropertyName("original_source_text")] string? OriginalSourceText,
    [property: JsonPropertyName("is_explicit_obligation")] bool IsExplicitObligation,
    [property: JsonPropertyName("is_ambiguous")] bool IsAmbiguous,
    [property: JsonPropertyName("ai_interpretation_note")] string? AiInterpretationNote,
    [property: JsonPropertyName("confidence")] double Confidence);

public record PyAiExtractResponse(
    [property: JsonPropertyName("document_id")] string DocumentId,
    [property: JsonPropertyName("document_version_id")] string DocumentVersionId,
    [property: JsonPropertyName("document_classification")] string DocumentClassification,
    [property: JsonPropertyName("model_used")] string ModelUsed,
    [property: JsonPropertyName("prompt_version")] string PromptVersion,
    [property: JsonPropertyName("input_tokens")] int InputTokens,
    [property: JsonPropertyName("output_tokens")] int OutputTokens,
    [property: JsonPropertyName("requirements")] List<PyRequirementCandidate> Requirements,
    [property: JsonPropertyName("rejected_candidates_count")] int RejectedCandidatesCount,
    [property: JsonPropertyName("warnings")] List<string> Warnings);

public interface IDocumentIntelligenceClient
{
    Task<PyTextExtractResponse> ExtractTextAsync(PyTextExtractRequest request, CancellationToken ct = default);
    Task<PyAiExtractResponse> ExtractRequirementsAsync(PyAiExtractRequest request, CancellationToken ct = default);
}

public class DocumentIntelligenceClient : IDocumentIntelligenceClient
{
    private readonly HttpClient _http;
    private readonly InternalAuthOptions _auth;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public DocumentIntelligenceClient(HttpClient http, IOptions<InternalAuthOptions> auth)
    {
        _http = http;
        _auth = auth.Value;
    }

    public Task<PyTextExtractResponse> ExtractTextAsync(PyTextExtractRequest request, CancellationToken ct = default) =>
        PostSignedAsync<PyTextExtractRequest, PyTextExtractResponse>("/v1/extract/text", request, ct);

    public Task<PyAiExtractResponse> ExtractRequirementsAsync(PyAiExtractRequest request, CancellationToken ct = default) =>
        PostSignedAsync<PyAiExtractRequest, PyAiExtractResponse>("/v1/extract/requirements", request, ct);

    private async Task<TRes> PostSignedAsync<TReq, TRes>(string path, TReq payload, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(payload, JsonOpts);
        var bodyBytes = Encoding.UTF8.GetBytes(json);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var msg = Encoding.UTF8.GetBytes($"{timestamp}.").Concat(bodyBytes).ToArray();
        var sig = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(_auth.SharedSecret), msg)).ToLowerInvariant();

        using var msgReq = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new ByteArrayContent(bodyBytes)
        };
        msgReq.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        msgReq.Headers.Add("X-PCI-Timestamp", timestamp);
        msgReq.Headers.Add("X-PCI-Signature", sig);

        using var resp = await _http.SendAsync(msgReq, ct);
        var respBody = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Document Intelligence service returned {(int)resp.StatusCode}: {respBody}");

        return JsonSerializer.Deserialize<TRes>(respBody, JsonOpts)
            ?? throw new InvalidOperationException("Empty response from Document Intelligence service.");
    }
}
