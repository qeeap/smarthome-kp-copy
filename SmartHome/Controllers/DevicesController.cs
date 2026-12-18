using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SmartHome.Data;
using SmartHome.Domain.Entities;
using SmartHome.Domain.Enums;
using SmartHome.Models;

namespace SmartHome.Controllers
{
    [Authorize(Roles = "Owner,Guest")]
    public class DevicesController : Controller
    {
        private readonly ApplicationDbContext _context;

        public DevicesController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: Devices
        public async Task<IActionResult> Index()
        {
            return View(await AccessibleDevices().Include(d => d.Room).ToListAsync());
        }

        private IQueryable<Device> AccessibleDevices()
        {
            int userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var devices = _context.Devices.Where(d => d.Status != DeviceStatus.Decommissioned);
            if (User.IsInRole("Owner"))
                return devices.Where(d => d.OwnerId == userId);

            // В каждом гостевом разрешении номера доступных устройств хранятся в массиве JSON.
            return _context.Devices.FromSqlInterpolated($"""
                SELECT d.* FROM Devices AS d
                WHERE d.Status <> {(int)DeviceStatus.Decommissioned}
                  AND EXISTS (
                      SELECT 1 FROM GuestPermissions AS p
                      CROSS APPLY OPENJSON(p.AllowedDeviceIds) WITH (DeviceId int '$') AS allowed
                      WHERE p.OwnerId = d.OwnerId AND p.GuestId = {userId}
                        AND p.Status = {(int)PermissionStatus.Active}
                        AND p.ExpiresAt > SYSUTCDATETIME() AND allowed.DeviceId = d.Id
                  )
                """);
        }

        [HttpGet]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> Create()
        {
            await LoadDeviceFormAsync(GetCurrentOwnerId());
            return View();
        }

        [HttpPost]
        [Authorize(Roles = "Owner")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(DeviceFormModel form)
        {
            int ownerId = GetCurrentOwnerId();
            await ValidateDeviceFormAsync(form, ownerId);
            if (!ModelState.IsValid)
            {
                await LoadDeviceFormAsync(ownerId, form.RoomId);
                return View(form);
            }

            var device = new Device
            {
                Name = form.Name.Trim(),
                Type = form.Type,
                Model = form.Model.Trim(),
                RoomId = form.RoomId,
                OwnerId = ownerId,
                Status = DeviceStatus.Active,
                IsOnline = true
            };
            _context.Devices.Add(device);
            await _context.SaveChangesAsync();

            _context.EventLogs.Add(new EventLog
            {
                EventType = EventType.Info,
                Source = nameof(DevicesController),
                Description = $"Добавлено новое устройство: {device.Name}",
                UserId = ownerId,
                DeviceId = device.Id
            });
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> Edit(int id)
        {
            int ownerId = GetCurrentOwnerId();
            var device = await AccessibleDevices().AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
            if (device == null) return NotFound();

            await LoadDeviceFormAsync(ownerId, device.RoomId, device.Type);
            ViewData["EditId"] = id;
            return View(nameof(Create), new DeviceFormModel
            {
                Name = device.Name,
                Type = device.Type,
                Model = device.Model,
                RoomId = device.RoomId
            });
        }

        [HttpPost]
        [Authorize(Roles = "Owner")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, DeviceFormModel form)
        {
            int ownerId = GetCurrentOwnerId();
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var device = await AccessibleDevices().FirstOrDefaultAsync(d => d.Id == id);
            if (device == null) return NotFound();

            await ValidateDeviceFormAsync(form, ownerId, device.Type);
            if (!ModelState.IsValid)
            {
                await LoadDeviceFormAsync(ownerId, form.RoomId, device.Type);
                ViewData["EditId"] = id;
                return View(nameof(Create), form);
            }

            device.Name = form.Name.Trim();
            device.Type = form.Type;
            device.Model = form.Model.Trim();
            device.RoomId = form.RoomId;
            device.UpdateAt = DateTime.UtcNow;
            _context.EventLogs.Add(new EventLog
            {
                EventType = EventType.Info,
                Source = nameof(DevicesController),
                Description = $"Изменено устройство: {device.Name}",
                UserId = ownerId,
                DeviceId = device.Id
            });
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return RedirectToAction(nameof(Index));
        }

        private int GetCurrentOwnerId() => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        private async Task ValidateDeviceFormAsync(DeviceFormModel form, int ownerId, string? savedType = null)
        {
            if (!string.IsNullOrWhiteSpace(form.Name) && (form.Name.Trim().Length < 2 || !form.Name.Any(char.IsLetterOrDigit)))
                ModelState.AddModelError(nameof(form.Name), "Название должно содержать от двух символов, включая букву или цифру.");

            if (!string.IsNullOrWhiteSpace(form.Type) && form.Type != savedType && !DeviceFormModel.Types.Contains(form.Type))
                ModelState.AddModelError(nameof(form.Type), "Выберите тип устройства из списка.");

            if (form.RoomId.HasValue && !await _context.Rooms.AnyAsync(r => r.Id == form.RoomId && r.OwnerId == ownerId))
                ModelState.AddModelError(nameof(form.RoomId), "Выберите помещение своего дома.");
        }

        private async Task LoadDeviceFormAsync(int ownerId, int? roomId = null, string? savedType = null)
        {
            ViewBag.Rooms = new SelectList(
                await _context.Rooms.Where(r => r.OwnerId == ownerId).OrderBy(r => r.Name).ToListAsync(),
                "Id", "Name", roomId);
            var types = DeviceFormModel.Types.ToList();
            if (!string.IsNullOrWhiteSpace(savedType) && !types.Contains(savedType))
                types.Add(savedType);
            ViewBag.DeviceTypes = new SelectList(types);
        }

        // POST: Devices/TogglePower/5
        [HttpPost]
        public async Task<IActionResult> TogglePower(int id, string command = "Toggle")
        {
            if (!ModelState.IsValid || command is not ("On" or "Off" or "Toggle"))
                return BadRequest("Недопустимая команда устройства.");

            int userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var device = await AccessibleDevices().FirstOrDefaultAsync(d => d.Id == id);
            if (device == null) return NotFound();

            if (device.Status == DeviceStatus.Active)
            {
                bool stateWasOn = device.PowerState;
                bool success = device.ApplyCommand(command);
                if (!success)
                    TempData["DeviceError"] = "Устройство не отвечает на команды.";
                if (success && stateWasOn == device.PowerState)
                {
                    await transaction.CommitAsync();
                    return RedirectToAction(nameof(Index));
                }
                if (success)
                {
                    _context.EventLogs.Add(new EventLog
                    {
                        Timestamp = DateTime.UtcNow,
                        EventType = EventType.Info,
                        Source = "DevicesController",
                        Description = $"Устройство «{device.Name}»: питание {(device.PowerState ? "включено" : "выключено")}",
                        UserId = userId,
                        DeviceId = device.Id
                    });
                    await _context.SaveChangesAsync();
                }
            }
            else
            {
                TempData["DeviceError"] = "Устройство неактивно.";
            }

            await transaction.CommitAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> Archive()
        {
            int ownerId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var devices = await _context.Devices.AsNoTracking()
                .Where(d => d.OwnerId == ownerId)
                .Include(d => d.Room)
                .OrderBy(d => d.Name)
                .ThenBy(d => d.Id)
                .ToListAsync();

            ViewBag.ArchiveCandidates = new SelectList(
                devices.Where(d => d.Status != DeviceStatus.Decommissioned)
                    .Select(d => new { d.Id, Label = d.Room == null ? d.Name : $"{d.Name} — {d.Room.Name}" }),
                "Id", "Label");

            return View(devices.Where(d => d.Status == DeviceStatus.Decommissioned).ToList());
        }

        // POST: Devices/Decommission/5
        [HttpPost]
        [Authorize(Roles = "Owner")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Decommission(int id, bool returnToArchive = false)
        {
            int ownerId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var device = await _context.Devices.FirstOrDefaultAsync(d => d.Id == id && d.OwnerId == ownerId);

            if (device != null && device.Status != DeviceStatus.Decommissioned)
            {
                device.Decommission();
                _context.EventLogs.Add(new EventLog
                {
                    Timestamp = DateTime.UtcNow,
                    EventType = EventType.Warning,
                    Source = "DevicesController",
                    Description = $"Устройство «{device.Name}» снято с учёта",
                    UserId = ownerId,
                    DeviceId = device.Id
                });
                await _context.SaveChangesAsync();
            }

            await transaction.CommitAsync();
            return RedirectToAction(returnToArchive ? nameof(Archive) : nameof(Index));
        }
    }
}
