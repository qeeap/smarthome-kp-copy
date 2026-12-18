using System.ComponentModel.DataAnnotations;
using SmartHome.Domain.Enums;

namespace SmartHome.Models;

public sealed class DeviceFormModel
{
    public static IReadOnlyList<string> Types { get; } =
        ["Освещение", "Климат-контроль", "Безопасность", "Розетка", "Бытовая техника"];

    [Required(ErrorMessage = "Введите название устройства.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Введите от 2 до 100 символов.")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Выберите тип устройства.")]
    public string Type { get; set; } = "";

    [Required(ErrorMessage = "Укажите модель устройства.")]
    [StringLength(100, ErrorMessage = "Название модели должно быть не длиннее 100 символов.")]
    public string Model { get; set; } = "";

    public int? RoomId { get; set; }
}

public sealed class SensorFormModel
{
    [Required(ErrorMessage = "Введите название датчика.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Введите от 2 до 100 символов.")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Выберите тип датчика.")]
    [EnumDataType(typeof(SensorType), ErrorMessage = "Выберите тип датчика из списка.")]
    public SensorType? Type { get; set; }

    [Required(ErrorMessage = "Укажите единицу измерения.")]
    [StringLength(24, ErrorMessage = "Единица измерения должна быть не длиннее 24 символов.")]
    public string Unit { get; set; } = "";

    [Required(ErrorMessage = "Выберите помещение своего дома.")]
    public int? RoomId { get; set; }
}
