using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RepairConnect.Controllers;

// Lets the deployment pipeline (and the examiner) confirm which commit is running.
[Route("api/version")]
[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class VersionController(IConfiguration configuration) : ApiControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new
    {
        // Render sets RENDER_GIT_COMMIT on every deploy; App:Commit covers other hosts.
        commit = configuration["RENDER_GIT_COMMIT"] ?? configuration["App:Commit"] ?? "unknown"
    });
}
