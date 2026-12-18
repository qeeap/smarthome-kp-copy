"""Проверка форм SmartHome на отдельной тестовой базе с двумя владельцами и гостем."""
import html
import re
import sys
from datetime import datetime, timedelta, timezone
from http.cookiejar import CookieJar
from urllib.error import HTTPError
from urllib.parse import parse_qs, urlencode, urlparse
from urllib.request import HTTPCookieProcessor, build_opener
from uuid import uuid4

ROOT = sys.argv[1].rstrip("/")
RUN = uuid4().hex[:12]
PASSWORD = "Test1" + uuid4().hex


class Session:
    def __init__(self):
        self.client = build_opener(HTTPCookieProcessor(CookieJar()))

    def fetch(self, path, data=None):
        body = urlencode(data, doseq=True).encode() if data is not None else None
        with self.client.open(ROOT + path, body, timeout=30) as response:
            self.location = response.geturl()
            return html.unescape(response.read().decode("utf-8"))

    def submit(self, page, action, **fields):
        form = self.fetch(page)
        token = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', form)
        assert token, page
        return self.fetch(action, dict(fields, __RequestVerificationToken=token[1]))


def account(name):
    return dict(Login=name + RUN, Password=PASSWORD, FullName=name + " Test", Email=name + RUN + "@example.test")


def device(session, name):
    page = session.submit("/Devices/Create", "/Devices/Create", Name=name, Type="Освещение", Model="Test")
    assert name in page
    return re.search(r'/Devices/TogglePower/(\d+)', page)[1]


owner, other, guest = Session(), Session(), Session()
assert "Login" in owner.fetch("/") or "/Account/Login" in owner.location
invalid_account = account("invalid")
invalid_account.update(Login="??", Password="123", Email="bad-email", FullName="123")
page = owner.submit("/Account/Register", "/Account/Register", **invalid_account)
assert urlparse(owner.location).path == "/Account/Register"
assert "Логин должен содержать от 3 до 32 символов." in page
assert "Пароль должен содержать от 8 до 128 символов." in page
invalid_name = account("invalid")
invalid_name["FullName"] = "123"
page = owner.submit("/Account/Register", "/Account/Register", **invalid_name)
assert "Укажите фамилию и имя буквами." in page
for session, name in [(owner, "owner"), (other, "other")]:
    page = session.submit("/Account/Register", "/Account/Register", **account(name))
    assert "Мои устройства" in page

lamp = "Lamp" + RUN
lamp_id = device(owner, lamp)
second_lamp = "Second" + RUN
second_id = device(other, second_lamp)
assert lamp not in other.fetch("/Devices")
sensor_name = "Temperature" + RUN
missing_room = owner.submit("/Sensor/Create", "/Sensor/Create", Name=sensor_name, Type="Temperature", Unit="C")
assert "Выберите помещение своего дома." in missing_room
assert sensor_name not in owner.fetch("/Sensor")

def room(session, name):
    session.submit("/Room/Create", "/Room/Create", Name=name, Floor="1", Area="12")
    form = session.fetch("/Sensor/Create")
    return re.search(r'<option value="(\d+)">' + re.escape(name) + '</option>', form)[1]


foreign_room_id = room(other, "ForeignRoom" + RUN)
foreign_room = owner.submit("/Sensor/Create", "/Sensor/Create", Name=sensor_name,
                            Type="Temperature", Unit="C", RoomId=foreign_room_id)
assert "Выберите помещение своего дома." in foreign_room
assert sensor_name not in owner.fetch("/Sensor")

room_id = room(owner, "Room" + RUN)
page = owner.submit("/Sensor/Create", "/Sensor/Create", Name=sensor_name, Type="Temperature", Unit="C", RoomId=room_id)
assert sensor_name in page and sensor_name not in other.fetch("/Sensor")
sensor_id = re.search(r'name="sensorId" value="(\d+)"', page)[1]
# Сохранение помещения через обе формы редактирования.
new_room_id = room(owner, "NewRoom" + RUN)
device_edit = "/Devices/Edit/" + lamp_id
sensor_edit = "/Sensor/Edit/" + sensor_id
assert device_edit in owner.fetch("/Devices")
assert sensor_edit in owner.fetch("/Sensor")

page = owner.submit(device_edit, device_edit, Name=lamp, Type="Неверный тип",
                    Model="Test", RoomId=new_room_id)
assert "Выберите тип устройства из списка." in page
page = owner.submit(device_edit, device_edit, Name=lamp, Type="Освещение",
                    Model="Новая модель", RoomId=new_room_id)
assert "NewRoom" + RUN in page and "Новая модель" in page

page = owner.submit(sensor_edit, sensor_edit, Name=sensor_name, Type="Temperature",
                    Unit="C", RoomId=foreign_room_id)
assert "Выберите помещение своего дома." in page
page = owner.submit(sensor_edit, sensor_edit, Name=sensor_name, Type="Temperature",
                    Unit="C", RoomId=new_room_id)
assert "NewRoom" + RUN in page and sensor_name in page
for foreign_page in [device_edit, sensor_edit]:
    try:
        other.fetch(foreign_page)
    except HTTPError as err:
        assert err.code == 404
    else:
        raise AssertionError("Открылась форма редактирования чужого оборудования.")

page = owner.submit("/GuestPermission/CreateGuest", "/GuestPermission/CreateGuest", **account("guest"))
guest_id = parse_qs(urlparse(owner.location).query)["guestId"][0]
future = (datetime.now() + timedelta(days=2)).strftime("%Y-%m-%dT%H:%M")
def grant():
    return owner.submit("/GuestPermission/Create", "/GuestPermission/Create",
                        guestId=guest_id, expiresAt=future, selectedDeviceIds=lamp_id)

grant()
page = grant()
grants = re.findall(r'/GuestPermission/Revoke/(\d+)', page)
assert len(grants) == 2
guest.submit("/Account/Login", "/Account/Login", Login="guest"+RUN, Password=PASSWORD)
toggle = "/Devices/TogglePower/" + lamp_id
assert lamp in guest.fetch("/Devices") and second_lamp not in guest.fetch("/Devices")

# Ссылка остаётся видимой при переходе из списка устройств в уведомления.
for session, label in [(owner, "Мои устройства"), (guest, "Доступные устройства")]:
    notifications = session.fetch("/Notification")
    match = re.search(r'<a\b[^>]*id="devices-quick-link"[^>]*>(.*?)</a>', notifications, re.S)
    assert match and match[1].strip() == label
    href = re.search(r'href="([^"]+)"', match[0])
    assert href and lamp in session.fetch(href[1])

def revoke(permission):
    owner.submit("/GuestPermission", "/GuestPermission/Revoke/" + permission)
revoke(grants[0])
assert "<strong>Питание:</strong> Включено" in guest.submit("/Devices", toggle, command="On")
assert "<strong>Питание:</strong> Включено" in guest.submit("/Devices", toggle, command="On")
assert lamp in owner.fetch("/Event") and lamp not in other.fetch("/Event")
assert ("guest" + RUN) in owner.fetch("/Event")
assert lamp not in owner.fetch("/Event?from=2000-01-01&to=2000-01-02")
revoke(grants[1])
assert lamp not in guest.fetch("/Devices")
try:
    guest.submit("/Devices", toggle, command="On")
except HTTPError as denied:
    assert denied.code == 404
else:
    raise AssertionError("Гость смог переключить устройство после отзыва доступа.")

assert "<strong>Питание:</strong> Выключено" in owner.submit("/Devices", toggle, command="Off")
rule = "Threshold" + RUN
page = owner.submit("/Scenario/Create", "/Scenario/Create", name=rule, sensorId=sensor_id, op=">",
                    threshold="20", deviceId=lamp_id, commandType="On")
assert rule in page
for value in ["20", "21"]:
    owner.submit("/Sensor", "/Sensor/SimulateReading", sensorId=sensor_id, value=value)
    is_on = "<strong>Питание:</strong> Включено" in owner.fetch("/Devices")
    assert is_on == (value == "21")
assert rule in owner.fetch("/Notification") and rule not in other.fetch("/Notification")
journal = owner.fetch("/Event")
assert "Автоматизация" in journal and f"«{sensor_name}» — 21 C" in journal
archive = "/Devices/Archive"
assert archive in owner.fetch("/Devices")
assert archive not in guest.fetch("/Devices")
guest.fetch(archive)
assert urlparse(guest.location).path == "/Account/AccessDenied"

assert second_lamp not in owner.fetch(archive)
owner.submit(archive, "/Devices/Decommission", id=second_id, returnToArchive="true")
assert second_lamp in other.fetch("/Devices")

page = owner.submit(archive, "/Devices/Decommission", id=lamp_id, returnToArchive="true")
assert urlparse(owner.location).path == archive and lamp in page
assert "Снято с учёта" in page and second_lamp not in page
assert lamp not in owner.fetch("/Devices") and lamp not in other.fetch(archive)
assert f"Устройство «{lamp}» снято с учёта" in owner.fetch("/Event")
print("Проверка пройдена. Подтверждены управление, гостевой доступ, автоматизация, журнал и архив.")
