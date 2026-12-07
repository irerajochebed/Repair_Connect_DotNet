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
        // Set App:Commit (env var App__Commit) to the deployed commit hash.
        commit = configuration["App:Commit"] ?? "unknown"
    });
}
