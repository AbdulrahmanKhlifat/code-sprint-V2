using backend.Business;
using backend.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

/// <summary>
/// S4 Privacy Audit Endpoint: returns only already-redacted outbound AI/parser payload previews
/// proving that zero student names, student numbers, phone numbers, or HU report URLs ever leave the server.
/// </summary>
[ApiController]
[Route("api/audit")]
public class AuditController : ControllerBase
{
    private readonly IPiiRedactorService _piiRedactor;

    public AuditController(IPiiRedactorService piiRedactor)
    {
        _piiRedactor = piiRedactor;
    }

    [HttpGet("ai-outbound")]
    public ActionResult<AiOutboundAuditResponseDto> GetOutboundAudit()
    {
        var entries = _piiRedactor.GetRecentAuditEntries(20);
        return Ok(new AiOutboundAuditResponseDto(entries));
    }
}
