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
    [Authorize(Roles = "Owner")]
    public class SensorController : Controller
    {
        private readonly ApplicationDbContext _context;

        public SensorController(ApplicationDbContext context)
        {
            _context = context;
        }

        private int GetCurrentUserId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        }

        // GET: Sensor
        public async Task<IActionResult> Index()
        {
            int ownerId = GetCurrentUserId();

            var sensors = await _context.Sensors
                .Include(s => s.Room)
                .Include(s => s.Readings.OrderByDescending(r => r.Timestamp).Take(5))
                .Where(s => s.OwnerId == ownerId)
                .ToListAsync();

            return View(sensors);
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadRoomsAsync(GetCurrentUserId());
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(SensorFormModel form)
        {
            int ownerId = GetCurrentUserId();
            await ValidateSensorFormAsync(form, ownerId);
            if (!ModelState.IsValid)
            {
                await LoadRoomsAsync(ownerId, form.RoomId);
                return View(form);
            }

            var sensor = new Sensor
            {
                Name = form.Name.Trim(),
                Type = form.Type!.Value,
                Unit = form.Unit.Trim(),
                RoomId = form.RoomId,
                OwnerId = ownerId
            };
            _context.Sensors.Add(sensor);
            await _context.SaveChangesAsync();

            _context.EventLogs.Add(new EventLog
            {
                EventType = EventType.Info,
                Source = nameof(SensorController),
                Description = $"Добавлен датчик: {sensor.Name}",
                UserId = ownerId,
                SensorId = sensor.Id
            });
            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            int ownerId = GetCurrentUserId();
            var sensor = await _context.Sensors.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id && s.OwnerId == ownerId);
            if (sensor == null) return NotFound();

            await LoadRoomsAsync(ownerId, sensor.RoomId);
            ViewData["EditId"] = id;
            return View(nameof(Create), new SensorFormModel
            {
                Name = sensor.Name,
                Type = sensor.Type,
                Unit = sensor.Unit,
                RoomId = sensor.RoomId
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, SensorFormModel form)
        {
            int ownerId = GetCurrentUserId();
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var sensor = await _context.Sensors.FirstOrDefaultAsync(s => s.Id == id && s.OwnerId == ownerId);
            if (sensor == null) return NotFound();

            await ValidateSensorFormAsync(form, ownerId);
            if (ModelState.IsValid && (form.Type != sensor.Type || form.Unit.Trim() != sensor.Unit) &&
                (await _context.SensorReadings.AnyAsync(r => r.SensorId == id) ||
                 await _context.Triggers.AnyAsync(t => t.SensorId == id)))
            {
                ModelState.AddModelError("", "Тип и единицу измерения можно изменить до записи показаний и создания сценариев с этим датчиком.");
            }

            if (!ModelState.IsValid)
            {
                await LoadRoomsAsync(ownerId, form.RoomId);
                ViewData["EditId"] = id;
                return View(nameof(Create), form);
            }

            sensor.Name = form.Name.Trim();
            sensor.Type = form.Type!.Value;
            sensor.Unit = form.Unit.Trim();
            sensor.RoomId = form.RoomId;
            _context.EventLogs.Add(new EventLog
            {
                EventType = EventType.Info,
                Source = nameof(SensorController),
                Description = $"Изменён датчик: {sensor.Name}",
                UserId = ownerId,
                SensorId = sensor.Id
            });
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return RedirectToAction(nameof(Index));
        }

        private async Task ValidateSensorFormAsync(SensorFormModel form, int ownerId)
        {
            if (!string.IsNullOrWhiteSpace(form.Name) && (form.Name.Trim().Length < 2 || !form.Name.Any(char.IsLetterOrDigit)))
                ModelState.AddModelError(nameof(form.Name), "Название должно содержать от двух символов, включая букву или цифру.");

            if (form.RoomId.HasValue && !await _context.Rooms.AnyAsync(r => r.Id == form.RoomId && r.OwnerId == ownerId))
                ModelState.AddModelError(nameof(form.RoomId), "Выберите помещение своего дома.");
        }

        private async Task LoadRoomsAsync(int ownerId, int? roomId = null)
        {
            ViewBag.Rooms = new SelectList(
                await _context.Rooms.Where(r => r.OwnerId == ownerId).OrderBy(r => r.Name).ToListAsync(),
                "Id", "Name", roomId);
        }

        // POST: Sensor/ToggleActive/5
        [HttpPost]
        public async Task<IActionResult> ToggleActive(int id)
        {
            int ownerId = GetCurrentUserId();
            var sensor = await _context.Sensors
                .Include(s => s.Room)
                .FirstOrDefaultAsync(s => s.Id == id && s.OwnerId == ownerId);

            if (sensor != null)
            {
                if (sensor.IsActive)
                    sensor.Deactivate();
                else
                    sensor.Activate();

                await _context.SaveChangesAsync();

                _context.EventLogs.Add(new EventLog
                {
                    Timestamp = DateTime.UtcNow,
                    EventType = EventType.Info,
                    Source = "SensorController",
                    Description = $"Датчик {sensor.Name} {(sensor.IsActive ? "активирован" : "деактивирован")}",
                    UserId = ownerId,
                    SensorId = sensor.Id
                });
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        // POST: Sensor/SimulateReading
        [HttpPost]
        public async Task<IActionResult> SimulateReading(int sensorId, double? value)
        {
            int ownerId = GetCurrentUserId();
            var sensor = await _context.Sensors
                .Include(s => s.Room)
                .FirstOrDefaultAsync(s => s.Id == sensorId && s.OwnerId == ownerId);

            if (sensor == null) return NotFound();

            if (!ModelState.IsValid || value == null || !double.IsFinite(value.Value))
                return BadRequest("Введите конечное числовое показание.");

            if (!sensor.IsActive)
            {
                TempData["Error"] = "Датчик деактивирован, показания не принимаются.";
                return RedirectToAction(nameof(Index));
            }

            // 1. Создаем новое показание
            var reading = new SensorReading
            {
                SensorId = sensor.Id,
                Value = value.Value,
                Unit = sensor.Unit,
                Timestamp = DateTime.UtcNow
            };
            _context.SensorReadings.Add(reading);

            // 2. Логируем показание
            _context.EventLogs.Add(new EventLog
            {
                Timestamp = DateTime.UtcNow,
                EventType = EventType.Info,
                Source = "SensorController",
                Description = $"Датчик '{sensor.Name}' зафиксировал значение: {value} {sensor.Unit}",
                UserId = ownerId,
                SensorId = sensor.Id
            });

            // 3. ПРОВЕРКА СЦЕНАРИЕВ (Scenario Engine)
            var activeScenarios = await _context.Scenarios
                .Include(s => s.Triggers)
                .Include(s => s.Actions)
                .Where(s => s.Status == ScenarioStatus.Active && s.AuthorId == ownerId)
                .ToListAsync();

            foreach (var scenario in activeScenarios)
            {
                // Проверяем, есть ли триггер на этот датчик
                var trigger = scenario.Triggers.FirstOrDefault(t => t.SensorId == sensor.Id);
                if (trigger != null && trigger.CheckCondition(value.Value))
                {
                    // Условие выполнено! Выполняем действия
                    foreach (var action in scenario.Actions)
                    {
                        var device = await _context.Devices.FirstOrDefaultAsync(d => d.Id == action.DeviceId && d.OwnerId == ownerId);
                        if (device != null && device.Status == DeviceStatus.Active)
                        {
                            // Выполняем команду над устройством
                            if (device.ApplyCommand(action.Type))
                            {
                                device.UpdateAt = DateTime.UtcNow;

                                // Логируем срабатывание сценария
                                _context.EventLogs.Add(new EventLog
                                {
                                    Timestamp = DateTime.UtcNow,
                                    EventType = EventType.Alert,
                                    Source = "ScenarioEngine",
                                    Description = $"Сценарий «{scenario.Name}»: датчик «{sensor.Name}» — {value.Value} {sensor.Unit}. Питание устройства «{device.Name}» {(device.PowerState ? "включено" : "выключено")}.",
                                    SensorId = sensor.Id,
                                    UserId = ownerId,
                                    DeviceId = device.Id,
                                    ScenarioId = scenario.Id
                                });

                                // Создаем уведомление владельцу
                                _context.Notifications.Add(new Notification
                                {
                                    UserId = ownerId,
                                    Subject = "Сработал сценарий",
                                    Text = $"Сценарий «{scenario.Name}» выполнен. Питание устройства «{device.Name}» {(device.PowerState ? "включено" : "выключено")}.",
                                    IsRead = false,
                                    IsSent = true,
                                    CreatedAt = DateTime.UtcNow,
                                    SentAt = DateTime.UtcNow
                                });
                            }
                        }
                    }
                }
            }
            await _context.SaveChangesAsync();

            TempData["Success"] = $"Показание {value} {sensor.Unit} записано.";
            return RedirectToAction(nameof(Index));
        }
    }
}