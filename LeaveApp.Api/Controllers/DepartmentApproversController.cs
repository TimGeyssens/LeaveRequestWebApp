using LeaveApp.Api.Data;
using LeaveApp.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LeaveApp.Api.Controllers;

[ApiController]
[Route("api/departments/{departmentId:int}/approvers")]
public class DepartmentApproversController : ControllerBase
{
    private readonly AppDbContext _db;

    public DepartmentApproversController(AppDbContext db)
    {
        _db = db;
    }

    public record DepartmentApproverDto(int DepartmentApproverID, int ApproverID, int UserID, string DisplayName, string Email);
    public record AddApproverDto(int UserID);

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Get(int departmentId)
    {
        var query = from da in _db.DepartmentApprovers
                    join a in _db.Approvers on da.ApproverID equals a.ApproverID
                    join u in _db.Users on a.UserID equals u.UserID
                    where da.DepartmentID == departmentId
                    select new DepartmentApproverDto(
                        da.DepartmentApproverID,
                        da.ApproverID,
                        u.UserID,
                        u.DisplayName,
                        u.Email);
        var list = await query.ToListAsync();
        return Ok(list);
    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Add(int departmentId, [FromBody] AddApproverDto dto)
    {
        var user = await _db.Users.FindAsync(dto.UserID);
        if (user == null) return NotFound("User not found");

        var approver = await _db.Approvers.FirstOrDefaultAsync(a => a.UserID == dto.UserID);
        if (approver == null)
        {
            approver = new Approver { UserID = dto.UserID };
            _db.Approvers.Add(approver);
            await _db.SaveChangesAsync();
        }

        var exists = await _db.DepartmentApprovers.AnyAsync(x => x.DepartmentID == departmentId && x.ApproverID == approver.ApproverID);
        if (!exists)
        {
            var link = new DepartmentApprover
            {
                DepartmentID = departmentId,
                ApproverID = approver.ApproverID
            };
            _db.DepartmentApprovers.Add(link);
            await _db.SaveChangesAsync();
        }

        // Return updated list
        return await Get(departmentId);
    }

    [HttpDelete("{departmentApproverId:int}")]
    [Authorize]
    public async Task<IActionResult> Remove(int departmentId, int departmentApproverId)
    {
        var link = await _db.DepartmentApprovers.FirstOrDefaultAsync(x => x.DepartmentApproverID == departmentApproverId && x.DepartmentID == departmentId);
        if (link == null) return NotFound();
        _db.DepartmentApprovers.Remove(link);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
