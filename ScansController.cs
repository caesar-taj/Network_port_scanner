using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Network_Port_Scanner.Data;
using Network_Port_Scanner.Models;
using Network_Port_Scanner.Services;
using YourProjectName.Services;

namespace Network_Port_Scanner.Controllers
{
    // The global filter in Program.cs already requires login for this controller.
    public class ScansController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ScanQueue _queue;
        private readonly TargetValidator _validator;

        public ScansController(AppDbContext db, ScanQueue queue, TargetValidator validator)
        {
            _db = db;
            _queue = queue;
            _validator = validator;
        }
        // Which scans may the current user see?
        private IQueryable<ScanJob> VisibleJobs()
        {
            var query = _db.ScanJobs.AsQueryable();

            if (User.IsInRole("Admin"))
                return query;                                 // everything

            if (User.IsInRole("Manager") &&
                int.TryParse(User.FindFirstValue("CompanyId"), out var companyId))
                return query.Where(j => j.User!.CompanyId == companyId);  // own company

            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            return query.Where(j => j.UserId == userId);      // only own scans
        }

        [HttpGet]
        public IActionResult New() => View(new NewScanViewModel());

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> New(NewScanViewModel model)
        {
            if (model.EndPort < model.StartPort)
                ModelState.AddModelError(nameof(model.EndPort), "End port must be greater than or equal to start port.");
            else if (model.EndPort - model.StartPort + 1 > 1024)
                ModelState.AddModelError(nameof(model.EndPort), "You can scan at most 1024 ports at a time.");

            if (!ModelState.IsValid) return View(model);

            var (ok, error, _) = await _validator.ValidateAsync(model.Target);
            if (!ok)
            {
                ModelState.AddModelError(nameof(model.Target), error!);
                return View(model);
            }

            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            var job = new ScanJob
            {
                Target = model.Target.Trim(),
                StartPort = model.StartPort,
                EndPort = model.EndPort,
                Status = ScanStatus.Pending,
                StartedAt = DateTime.UtcNow,
                UserId = userId
            };
            _db.ScanJobs.Add(job);
            await _db.SaveChangesAsync();

            await _queue.EnqueueAsync(job.Id);      // hand it to the background worker

            return RedirectToAction(nameof(Result), new { id = job.Id });
        }

        [HttpGet]
        public async Task<IActionResult> Result(int id)
        {
            var job = await VisibleJobs()
                .Include(j => j.Results)
                .Include(j => j.User)
                .FirstOrDefaultAsync(j => j.Id == id);

            // Not found OR not yours: same answer, so nobody can probe which ids exist
            if (job == null) return NotFound();

            return View(job);
        }

        [HttpGet]
        public async Task<IActionResult> History(
    string? target, ScanStatus? status, DateTime? fromDate, DateTime? toDate, int page = 1)
        {
            const int pageSize = 10;
            var query = VisibleJobs();

            if (!string.IsNullOrWhiteSpace(target))
            {
                var pattern = "%" + target.Trim() + "%";
                query = query.Where(j => EF.Functions.ILike(j.Target, pattern));   // case-insensitive "contains"
            }

            if (status.HasValue)
                query = query.Where(j => j.Status == status.Value);

            if (fromDate.HasValue)
            {
                var fromUtc = DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Local).ToUniversalTime();
                query = query.Where(j => j.StartedAt >= fromUtc);
            }

            if (toDate.HasValue)
            {
                var toUtc = DateTime.SpecifyKind(toDate.Value.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime();
                query = query.Where(j => j.StartedAt < toUtc);
            }

            var total = await query.CountAsync();
            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            var items = await query
                .OrderByDescending(j => j.StartedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(j => new ScanHistoryItem
                {
                    Id = j.Id,
                    Target = j.Target,
                    StartPort = j.StartPort,
                    EndPort = j.EndPort,
                    Status = j.Status,
                    StartedAt = j.StartedAt,
                    OpenCount = j.Results.Count,
                    ScannedBy = j.User!.FullName
                })
                .ToListAsync();

            return View(new ScanHistoryViewModel
            {
                Items = items,
                Target = target,
                Status = status,
                FromDate = fromDate,
                ToDate = toDate,
                Page = page,
                TotalPages = totalPages,
                TotalCount = total
            });
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            var job = await _db.ScanJobs
                .Include(j => j.User)
                .Include(j => j.Results)
                .FirstOrDefaultAsync(j => j.Id == id);

            if (job == null) return NotFound();
            return View(job);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var job = await _db.ScanJobs.FindAsync(id);
            if (job != null)
            {
                _db.ScanJobs.Remove(job);        // its ScanResults are deleted automatically (cascade)
                await _db.SaveChangesAsync();
            }
            return RedirectToAction(nameof(History));
        }
        [HttpGet]
        public async Task<IActionResult> Status(int id)
        {
            var job = await VisibleJobs()
                .Where(j => j.Id == id)
                .Select(j => new { j.Status })
                .FirstOrDefaultAsync();

            if (job == null) return NotFound();

            return Json(new
            {
                status = job.Status.ToString(),
                finished = job.Status == ScanStatus.Done || job.Status == ScanStatus.Failed
            });
        }
    }
}