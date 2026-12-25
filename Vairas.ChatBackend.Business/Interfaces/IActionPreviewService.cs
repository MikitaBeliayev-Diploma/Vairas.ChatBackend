namespace Vairas.ChatBackend.Business.Interfaces;

public interface IActionPreviewService
{
    /// <summary>The action exactly as it was prepared, with the fingerprint a person confirms.</summary>
    Task<PreviewResponse> GetAsync(Guid schoolId, Guid previewId, ChatActor actor, CancellationToken ct);

    /// <summary>
    /// Records that the person confirmed exactly this action. Nothing is carried out. A repeat returns the first
    /// confirmation with its original time.
    /// </summary>
    Task<ApprovalResponse> ApproveAsync(
        Guid schoolId,
        Guid previewId,
        ApprovalRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    );
}
