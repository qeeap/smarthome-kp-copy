using SmartHome.Domain.Entities;
using SmartHome.Domain.Enums;
using Xunit;

namespace SmartHome.Tests;

public class DeviceTests
{
    [Fact(DisplayName = "Устройство успешно включается")]
    public void ApplyCommand_On_TurnsDeviceOn()
    {
        var device = CreateDevice();

        var result = device.ApplyCommand("On");

        Assert.True(result);
        Assert.True(device.PowerState);
    }

    [Fact(DisplayName = "Устройство успешно выключается")]
    public void ApplyCommand_Off_TurnsDeviceOff()
    {
        var device = CreateDevice();
        device.PowerState = true;

        var result = device.ApplyCommand("Off");

        Assert.True(result);
        Assert.False(device.PowerState);
    }

    [Fact(DisplayName = "Команда переключения меняет состояние питания")]
    public void ApplyCommand_Toggle_ChangesPowerState()
    {
        var device = CreateDevice();

        Assert.True(device.ApplyCommand("Toggle"));
        Assert.True(device.PowerState);

        Assert.True(device.ApplyCommand("Toggle"));
        Assert.False(device.PowerState);
    }

    [Fact(DisplayName = "Устройство без связи отклоняет команду")]
    public void ApplyCommand_OfflineDevice_RejectsCommand()
    {
        var device = CreateDevice();
        device.MarkOffline();

        var result = device.ApplyCommand("On");

        Assert.False(result);
        Assert.False(device.PowerState);
    }

    [Fact(DisplayName = "Устройство, снятое с учёта, отклоняет команду включения")]
    public void ApplyCommand_DecommissionedDevice_RejectsOnCommand()
    {
        var device = CreateDevice();
        device.Decommission();

        var result = device.ApplyCommand("On");

        Assert.False(result);
        Assert.False(device.PowerState);
    }

    private static Device CreateDevice()
    {
        return new Device
        {
            Status = DeviceStatus.Active,
            IsOnline = true,
            PowerState = false
        };
    }
}
