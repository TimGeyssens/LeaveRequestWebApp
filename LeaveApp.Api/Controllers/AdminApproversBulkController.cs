using System.Globalization;
using System.Text;
using LeaveApp.Api.Data;
using LeaveApp.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/admin/approvers-bulk")]
public class AdminApproversBulkController : ControllerBase
{
    private readonly AppDbContext _db;
    public AdminApproversBulkController(AppDbContext db) { _db = db; }

    // CSV format (Excel-compatible):
    // DepartmentID,DepartmentName,ApproverADs (semicolon separated)
    [HttpGet("export")]
    [Authorize]
    public async Task<IActionResult> ExportCsv()
    {
        var departments = await _db.Departments.OrderBy(d => d.Name).ToListAsync();
        var deptApprovers = await (from d in _db.Departments
                        join dap in _db.DepartmentApprovers on d.DepartmentID equals dap.DepartmentID
                        join a in _db.Approvers on dap.ApproverID equals a.ApproverID
                        join u in _db.Users on a.UserID equals u.UserID
                        select new { d.DepartmentID, u.ADIdentifier }).ToListAsync();
        var byDept = deptApprovers.GroupBy(x => x.DepartmentID).ToDictionary(g => g.Key, g => g.Select(x => x.ADIdentifier).Distinct().ToList());

        var sb = new StringBuilder();
        sb.AppendLine("DepartmentID,DepartmentName,ApproverADs");
        foreach (var d in departments)
        {
            var list = byDept.TryGetValue(d.DepartmentID, out var ids) ? ids : new List<string>();
            var joined = string.Join(';', list);
            var safeName = (d.Name ?? string.Empty).Replace("\"", "\"\"");
            var safeJoined = (joined ?? string.Empty).Replace("\"", "\"\"");
            sb.AppendLine($"{d.DepartmentID},\"{safeName}\",\"{safeJoined}\"");
        }
        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        return File(bytes, "text/csv", "approvers_departments.csv");
    }

    public class ImportResult { public int Processed { get; set; } public int Updated { get; set; } public int Errors { get; set; } public List<string> Messages { get; set; } = new(); }

    [HttpPost("import")]
    [Authorize]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> ImportCsv([FromForm] IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest("No file uploaded.");
        using var stream = file.OpenReadStream();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var result = new ImportResult();
        string? header = await reader.ReadLineAsync();
        if (header == null || !header.StartsWith("DepartmentID", StringComparison.OrdinalIgnoreCase))
            return BadRequest("Invalid CSV header. Expected: DepartmentID,DepartmentName,ApproverADs");

        string? line;
        while ((line = await reader.ReadLineAsync()) != null)
        {
            result.Processed++;
            try
            {
                // Simple CSV parsing for our columns: id, "name", "a;b;c"
                var parts = SplitCsv(line);
                if (parts.Count < 3) { result.Errors++; result.Messages.Add($"Line {result.Processed}: not enough columns"); continue; }
                if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var deptId))
                { result.Errors++; result.Messages.Add($"Line {result.Processed}: invalid DepartmentID"); continue; }
                var approverList = (parts[2] ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
                var dept = await _db.Departments.FindAsync(deptId);
                if (dept == null) { result.Errors++; result.Messages.Add($"Line {result.Processed}: department {deptId} not found"); continue; }

                // Current links
                var currentLinks = await _db.DepartmentApprovers.Where(x => x.DepartmentID == deptId).ToListAsync();
                var currentApproverIds = currentLinks.Select(x => x.ApproverID).ToHashSet();
                var approverMap = await _db.Approvers.ToDictionaryAsync(a => a.ApproverID, a => a);
                var userByAd = await _db.Users.ToDictionaryAsync(u => u.ADIdentifier, u => u);

                // Resolve desired approvers by ADIdentifier
                var desiredApproverIds = new HashSet<int>();
                foreach (var ad in approverList)
                {
                    if (!userByAd.TryGetValue(ad, out var user))
                    {
                        // Create minimal user record for mapping
                        user = new User { ADIdentifier = ad, DisplayName = ad, Email = ad };
                        _db.Users.Add(user);
                        await _db.SaveChangesAsync();
                        userByAd[ad] = user;
                    }
                    // Ensure an Approver entity exists for this user
                    var approver = await _db.Approvers.FirstOrDefaultAsync(a => a.UserID == user.UserID);
                    if (approver == null)
                    {
                        approver = new Approver { UserID = user.UserID };
                        _db.Approvers.Add(approver);
                        await _db.SaveChangesAsync();
                    }
                    desiredApproverIds.Add(approver.ApproverID);
                }

                // Remove links not desired
                var toRemove = currentLinks.Where(cl => !desiredApproverIds.Contains(cl.ApproverID)).ToList();
                if (toRemove.Count > 0) _db.DepartmentApprovers.RemoveRange(toRemove);

                // Add missing links
                var existing = currentLinks.Select(cl => cl.ApproverID).ToHashSet();
                var toAdd = desiredApproverIds.Except(existing).Select(aid => new DepartmentApprover { DepartmentID = deptId, ApproverID = aid }).ToList();
                if (toAdd.Count > 0) _db.DepartmentApprovers.AddRange(toAdd);

                await _db.SaveChangesAsync();
                result.Updated++;
            }
            catch (Exception ex)
            {
                result.Errors++;
                result.Messages.Add($"Line {result.Processed}: {ex.Message}");
            }
        }

        return Ok(result);
    }

    private static List<string> SplitCsv(string line)
    {
        var res = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else inQuotes = !inQuotes;
            }
            else if (c == ',' && !inQuotes)
            {
                res.Add(sb.ToString()); sb.Clear();
            }
            else sb.Append(c);
        }
        res.Add(sb.ToString());
        return res;
    }
}
