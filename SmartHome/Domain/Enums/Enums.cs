using System.ComponentModel.DataAnnotations;

namespace SmartHome.Domain.Enums
{
    public enum UserRole { Guest, System, Owner }

    public enum DeviceStatus { Inactive, Active, Error, Decommissioned }

    public enum ScenarioStatus { Draft, Active, Inactivate }

    public enum EventType { Info, Warning, Error, Alert }

    public enum SensorType
    {
        [Display(Name = "Температура")] Temperature,
        [Display(Name = "Влажность")] Humidity,
        [Display(Name = "Движение")] Motion,
        [Display(Name = "Дым")] Smoke,
        [Display(Name = "Освещённость")] Light
    }

    public enum PermissionStatus { Active, Suspended, Expired, Revoked }
}