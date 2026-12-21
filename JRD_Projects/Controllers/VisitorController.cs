using JRD_Projects.Data;
using JRD_Projects.Models;
using JRD_Projects.Services;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using Newtonsoft.Json.Linq;

namespace JRD_Projects.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class VisitorController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly EmailService _email;
        private readonly ILogger<VisitorController> _logger;

        public VisitorController(AppDbContext db, EmailService email, ILogger<VisitorController> logger)
        {
            _db = db;
            _email = email;
            _logger = logger;
        }

        private static readonly TimeZoneInfo CalgaryTZ =
            TimeZoneInfo.FindSystemTimeZoneById("America/Edmonton");

        public class VisitDto
        {
            public string? Email { get; set; }
        }

        // ⭐ CLEAN IP EXTRACTION (Cloudflare, Azure, Nginx, localhost)
        private string GetClientIp()
        {
            string? ip = null;

            if (Request.Headers.ContainsKey("CF-Connecting-IP"))
                ip = Request.Headers["CF-Connecting-IP"];

            else if (Request.Headers.ContainsKey("X-Forwarded-For"))
                ip = Request.Headers["X-Forwarded-For"]
                    .ToString()
                    .Split(',')[0]
                    .Trim();

            else if (Request.Headers.ContainsKey("X-Real-IP"))
                ip = Request.Headers["X-Real-IP"];

            if (string.IsNullOrWhiteSpace(ip))
                ip = HttpContext.Connection.RemoteIpAddress?.ToString();

            if (string.IsNullOrWhiteSpace(ip) || ip == "::1")
                ip = "127.0.0.1";

            return ip;
        }

        // ⭐ LOCATION LOOKUP
        private static async Task<string> LookupLocation(string ip)
        {
            try
            {
                var cleanIp = ip.Split(':')[0];
                using var http = new HttpClient();
                var json = await http.GetStringAsync($"http://ip-api.com/json/{cleanIp}");
                var data = JObject.Parse(json);

                var city = data["city"]?.ToString();
                var country = data["country"]?.ToString();

                if (!string.IsNullOrEmpty(city) && !string.IsNullOrEmpty(country))
                    return $"{city}, {country}";

                if (!string.IsNullOrEmpty(country))
                    return country;

                return "Localhost";
            }
            catch
            {
                return "Unknown";
            }
        }

        // ⭐ LOG VISIT
        [HttpPost("visit")]
        public async Task<IActionResult> Visit([FromBody] VisitDto dto)
        {
            string ip = GetClientIp();
            string location = await LookupLocation(ip);

            DateTime calgaryTime = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow, CalgaryTZ);

            var entry = new VisitorLog
            {
                Location = location,
                Timestamp = calgaryTime,
                VisitorEmail = dto.Email
            };

            _db.VisitorLog.Add(entry);
            await _db.SaveChangesAsync();

            // ⭐ EMAIL NOTIFICATION
            string subject = $"New Login Detected: {dto.Email}";
            string body =
                $"A user has logged in.\n\n" +
                $"Email: {dto.Email}\n" +
                $"Location: {location}\n" +
                $"IP Address: {ip}\n" +
                $"Time (Calgary): {calgaryTime:yyyy-MM-dd HH:mm:ss}\n";

            bool emailNotificationSent = true;
            try
            {
                _email.Send(
                    to: "Roger.Delisle2410@gmail.com",
                    subject: subject,
                    body: body
                );
            }
            catch (Exception exception)
            {
                emailNotificationSent = false;
                _logger.LogError(exception, "Visitor {VisitorId} was saved, but its email notification failed", entry.Id);
            }

            return Ok(new { status = "ok", visitorId = entry.Id, emailNotificationSent });
        }

        // ⭐ LOG PROJECT CLICK
        [HttpPost("logClick")]
        public async Task<IActionResult> LogClick([FromBody] ProjectClickDto dto)
        {
            var visitor = await _db.VisitorLog.FindAsync(dto.VisitorId);
            if (visitor == null)
                return NotFound("Visitor not found");

            bool updated = dto.Project switch
            {
                "AI Docu Chat" => visitor.ClickAIDocuChat = true,
                "BCATP AI" => visitor.ClickBCATPAI = true,
                "Angular" => visitor.ClickAngular = true,
                "Delivery Simulation" => visitor.ClickDeliverySim = true,
                "React" => visitor.ClickReact = true,
                "Elevator Simulator" => visitor.ClickElevator = true,
                "Subway Simulator" => visitor.ClickSubway = true,
                "Python Project" => visitor.ClickPython = true,
                "JavaScript Puzzle" => visitor.ClickJSPuzzle = true,
                "BattleShips" => visitor.ClickBattleships = true,
                "CarMaintenance" => visitor.ClickCarMaintenance = true,
                "BCATPMVC" => visitor.ClickBCATPMVC = true,
                "BCATPArcGIS" => visitor.ClickBCATPArcGIS = true,
                "AIBusinessAnalyst" => visitor.ClickAIBusinessAnalyst = true,

                _ => false
            };

            if (!updated)
                return BadRequest("Unknown project name");

            await _db.SaveChangesAsync();
            return Ok(new { status = "updated" });
        }

        // ⭐ GET COUNTS
        [HttpGet("getcount")]
        public async Task<IActionResult> GetCount()
        {
            var total = await _db.VisitorLog.CountAsync();

            var todayUtc = DateTime.UtcNow.Date;

            var today = await _db.VisitorLog
                .Where(x => x.Timestamp >= todayUtc &&
                            x.Timestamp < todayUtc.AddDays(1))
                .CountAsync();

            return Ok(new { total, today });
        }

        // ⭐ PUBLIC HEALTH CHECK — NO LOGIN REQUIRED
        [AllowAnonymous]
        [HttpGet("health")]
        public IActionResult Health()
        {
            return Ok(new { status = "ok", time = DateTime.UtcNow });
        }
    }

    public class ProjectClickDto
    {
        public int VisitorId { get; set; }
        public string Project { get; set; } = "";
    }
}
