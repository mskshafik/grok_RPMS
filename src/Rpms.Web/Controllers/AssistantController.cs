using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace Rpms.Web.Controllers;

public class AssistantController : Controller
{
    private readonly AppDbContext _db;
    private readonly AssistantService _assistant;
    private readonly ActivityLog _log;
    public AssistantController(AppDbContext db, AssistantService assistant, ActivityLog log)
    {
        _db = db; _assistant = assistant; _log = log;
    }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "المساعد الذكي";
        ViewData["Nav"] = "assistant";
        var logs = await _db.AiLogs.AsNoTracking().Where(l => l.UserId == User.Id()).OrderByDescending(l => l.At).Take(12).ToListAsync();
        ViewBag.History = logs.OrderBy(l => l.At).ToList();
        ViewBag.Used = await _db.AiLogs.CountAsync(l => l.UserId == User.Id() && l.At >= Clock.Today);
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> Ask(string question)
    {
        if (string.IsNullOrWhiteSpace(question))
        { TempData["Err"] = "اكتب سؤالاً."; return RedirectToAction(nameof(Index)); }
        var reply = await _assistant.Ask(User.Id(), question);
        _log.Add(User, "سؤال", "مساعد", User.Id().ToString(), question.Trim());
        await _db.SaveChangesAsync();
        TempData["Ask"] = question.Trim();
        TempData["Answer"] = reply.Text;
        TempData["Table"] = reply.Headers.Count == 0 ? "" : JsonSerializer.Serialize(new { reply.Headers, reply.Rows });
        if (reply.Limited) TempData["Err"] = reply.Text;
        return RedirectToAction(nameof(Index));
    }
}
