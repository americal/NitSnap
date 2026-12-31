# Stands in for the Wayland desktop in the tests: answers a screenshot request with a copy of the given file.
import shutil
import sys

import dbus
import dbus.service
from dbus.mainloop.glib import DBusGMainLoop
from gi.repository import GLib

DBusGMainLoop(set_as_default=True)
bus = dbus.SessionBus()
name = dbus.service.BusName("org.freedesktop.portal.Desktop", bus)


class Request(dbus.service.Object):
    @dbus.service.signal("org.freedesktop.portal.Request", signature="ua{sv}")
    def Response(self, code, results):
        pass


class Desktop(dbus.service.Object):
    @dbus.service.method("org.freedesktop.portal.Screenshot", in_signature="sa{sv}", out_signature="o", sender_keyword="sender")
    def Screenshot(self, parent, options, sender=None):
        path = "/org/freedesktop/portal/desktop/request/%s/%s" % (sender[1:].replace(".", "_"), options["handle_token"])
        request = Request(bus, path)
        shutil.copy(sys.argv[1], "/tmp/portal shot.png")
        GLib.timeout_add(300, lambda: request.Response(dbus.UInt32(0), {"uri": "file:///tmp/portal%20shot.png"}))
        return dbus.ObjectPath(path)


Desktop(bus, "/org/freedesktop/portal/desktop")
GLib.timeout_add_seconds(90, lambda: sys.exit(0))
GLib.MainLoop().run()
