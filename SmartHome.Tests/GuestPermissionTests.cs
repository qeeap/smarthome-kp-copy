using SmartHome.Domain.Entities;
using SmartHome.Domain.Enums;
using Xunit;

namespace SmartHome.Tests;

public class GuestPermissionTests
{
    private const int AllowedDeviceId = 7;

    [Fact(DisplayName = "Действующее разрешение даёт доступ к выбранному устройству")]
    public void Allows_ActivePermissionForSelectedDevice_ReturnsTrue()
    {
        var permission = CreateActivePermission();

        Assert.True(permission.Allows(AllowedDeviceId));
    }

    [Fact(DisplayName = "Устройство вне списка недоступно гостю")]
    public void Allows_DeviceOutsidePermission_ReturnsFalse()
    {
        var permission = CreateActivePermission();

        Assert.False(permission.Allows(AllowedDeviceId + 1));
    }

    [Fact(DisplayName = "Просроченное разрешение не даёт доступ")]
    public void Allows_PastExpirationWithActiveStatus_ReturnsFalse()
    {
        var permission = CreateActivePermission();
        permission.ExpiresAt = DateTime.UtcNow.AddDays(-1);

        Assert.False(permission.Allows(AllowedDeviceId));
    }

    [Fact(DisplayName = "Отзыв действующего разрешения прекращает доступ")]
    public void Revoke_ActivePermission_RemovesAccess()
    {
        var permission = CreateActivePermission();
        Assert.True(permission.Allows(AllowedDeviceId));

        permission.Revoke();

        Assert.Equal(PermissionStatus.Revoked, permission.Status);
        Assert.False(permission.Allows(AllowedDeviceId));
    }

    private static GuestPermission CreateActivePermission()
    {
        return new GuestPermission
        {
            Status = PermissionStatus.Active,
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            AllowedDeviceIds = [AllowedDeviceId]
        };
    }
}
