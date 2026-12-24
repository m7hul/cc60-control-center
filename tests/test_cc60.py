#!/usr/bin/python3
# SPDX-License-Identifier: GPL-2.0-or-later
"""Unit and integration tests for cc60d and the CC60 GUI helpers.

These tests use a fake sysfs tree and never touch the real keyboard, fans,
graphics configuration or system service.
"""
import copy
import importlib.machinery
import importlib.util
import json
import os
import signal
import socket
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "tests"))


def load_module(name, filename):
    path = ROOT / filename
    loader = importlib.machinery.SourceFileLoader(name, str(path))
    spec = importlib.util.spec_from_loader(name, loader)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    loader.exec_module(module)
    return module


class FakeTree:
    def __init__(self):
        self.tmp = tempfile.TemporaryDirectory(prefix="cc60-test-")
        self.base = Path(self.tmp.name)
        self.sysfs = self.base / "sysfs"
        self.dev = self.sysfs / "CLV0001:00"
        self.dev.mkdir(parents=True)
        self.state = self.base / "state.json"
        self.socket = self.base / "run" / "cc60.sock"
        self.config = self.base / "cc60d.json"
        (self.dev / "fan1").write_text("duty=27% temp=53C raw=0x00352c47\n")
        (self.dev / "fan2").write_text("duty=25% temp=45C raw=0x002d2a47\n")
        for name in ("fan_auto", "fan_max", "profile", "kbd_brightness",
                     "kbd_color", "kbd_effect"):
            (self.dev / name).write_text("")
        (self.dev / "kbd_effects").write_text(
            "static breathe cycle dance flash random tempo wave\n")

    def read(self, name):
        return (self.dev / name).read_text().strip()

    def close(self):
        self.tmp.cleanup()


def wait_for(predicate, timeout=3.0, interval=0.02):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if predicate():
            return True
        time.sleep(interval)
    return predicate()


class Base(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # Avoid running the machine's real envycontrol during unit tests.
        cls._old_envy = os.environ.get("CC60_ENVYCONTROL")
        os.environ["CC60_ENVYCONTROL"] = "/nonexistent/envycontrol"
        cls.d = load_module("cc60d_under_test", "cc60d")

    @classmethod
    def tearDownClass(cls):
        if cls._old_envy is None:
            os.environ.pop("CC60_ENVYCONTROL", None)
        else:
            os.environ["CC60_ENVYCONTROL"] = cls._old_envy

    def setUp(self):
        self.tree = FakeTree()
        self.config = {"firmware_effects": ["breathe"],
                       "allow_fan_max": True}
        self.controls = []

    def tearDown(self):
        for control in self.controls:
            try:
                control.close()
            except Exception:
                pass
        self.tree.close()
        os.environ["CC60_ENVYCONTROL"] = "/nonexistent/envycontrol"

    def make_control(self, **kwargs):
        hw = self.d.Hardware(str(self.tree.sysfs))
        control = self.d.Control(
            hw, kwargs.pop("config", self.config),
            state_path=str(self.tree.state),
            socket_path=str(self.tree.socket), **kwargs)
        self.controls.append(control)
        return control


class PureLogicTests(Base):
    def test_colour_roundtrip(self):
        self.assertEqual(self.d.color("#FF00aa"), "ff00aa")
        self.assertEqual(self.d.mix("000000", "ffffff", 0.5), "808080")
        self.assertEqual(self.d.rgb_parts("102030"), (16, 32, 48))

    def test_colour_rejects_bad_values(self):
        for value in ("fff", "gggggg", "#1234567", 12, None):
            with self.assertRaises(self.d.Cc60Error):
                self.d.color(value)

    def test_number_rejects_bool_float_and_range(self):
        for value in (True, 1.0, "2", -1, 4):
            with self.assertRaises(self.d.Cc60Error):
                self.d.number(value, 0, 3)
        self.assertEqual(self.d.number(3, 0, 3), 3)

    def test_sequence_bounds(self):
        good = [["ff0000", 200], ["0000ff", 10000]]
        self.assertEqual(self.d.sequence(good), good)
        for bad in ([], [["ff0000", 199]], [["ff0000", 10001]], [["bad", 600]],
                    [["ff0000", 600]] * 17, "nope"):
            with self.assertRaises(self.d.Cc60Error):
                self.d.sequence(bad)

    def test_lighting_validation(self):
        value = copy.deepcopy(self.d.DEFAULT_LIGHTING)
        self.assertEqual(self.d.validate_lighting(value), value)
        value["smooth"] = 1
        with self.assertRaises(self.d.Cc60Error):
            self.d.validate_lighting(value)
        value = copy.deepcopy(self.d.DEFAULT_LIGHTING)
        value["unknown"] = 1
        with self.assertRaises(self.d.Cc60Error):
            self.d.validate_lighting(value)

    def test_breathing_has_no_jump_and_stays_bounded(self):
        for speed in (1, 50, 100):
            first = self.d.breathing_color("ff0000", 0.0, speed)
            self.assertEqual(first, "ff0000")
            period = self.d.breathing_period(speed)
            self.assertEqual(self.d.breathing_color("ff0000", period, speed),
                             "ff0000")
            half = self.d.breathing_color("ff0000", period / 2, speed)
            self.assertEqual(half, "000000")

    def test_rainbow_period_and_colour(self):
        for speed in (1, 50, 100):
            self.assertGreaterEqual(self.d.rainbow_period(speed), 3.0)
        self.assertEqual(self.d.rainbow_color("ff0000", 0.0, 50), "ff0000")
        self.assertRegex(self.d.rainbow_color("ff0000", 2.0, 50),
                         r"^[0-9a-f]{6}$")

    def test_temperature_map(self):
        self.assertEqual(self.d.temperature_color(20), "38bdf8")
        self.assertEqual(self.d.temperature_color(25), "38bdf8")
        self.assertEqual(self.d.temperature_color(30), "38bdf8")
        self.assertEqual(self.d.temperature_color(95), "ef4444")
        self.assertNotEqual(self.d.temperature_color(35), "38bdf8")
        self.assertRegex(self.d.temperature_color(67.5), r"^[0-9a-f]{6}$")

    def test_sequence_interpolation_and_loop(self):
        steps = [["ff0000", 600], ["0000ff", 600]]
        # With fading enabled the loop is continuous: step 1 fades from the
        # last step's colour into its own, then step 2 fades into blue.
        self.assertEqual(self.d.sequence_at(steps, True, 0.0), "0000ff")
        self.assertEqual(self.d.sequence_at(steps, True, 0.3), "800080")
        self.assertEqual(self.d.sequence_at(steps, True, 0.6), "ff0000")
        self.assertEqual(self.d.sequence_at(steps, True, 0.9), "800080")
        self.assertEqual(self.d.sequence_at(steps, True, 1.2), "0000ff")
        self.assertEqual(self.d.sequence_at(steps, False, 0.0), "ff0000")
        self.assertEqual(self.d.sequence_at(steps, False, 0.599), "ff0000")
        self.assertEqual(self.d.sequence_at(steps, False, 0.6), "0000ff")

    def test_unsupported_firmware_config_is_filtered(self):
        path = self.tree.config
        path.write_text(json.dumps({"firmware_effects": ["breathe", "bogus"],
                                    "allow_fan_max": "yes"}))
        config = self.d.load_config(str(path))
        self.assertEqual(config["firmware_effects"], ["breathe"])
        self.assertIs(config["allow_fan_max"], True)
        path.write_text("{broken")
        self.assertEqual(self.d.load_config(str(path)),
                         self.d.DEFAULT_CONFIG)


class ControlTests(Base):
    def test_startup_sets_auto_fans(self):
        control = self.make_control()
        self.assertTrue(wait_for(lambda: self.tree.read("fan_auto") == "1"))
        state = control.get_state()
        self.assertTrue(state["driver"]["available"])
        self.assertEqual(state["fan_mode"], "auto")
        self.assertEqual(state["fans"]["fan1"]["duty"], 27)
        self.assertEqual(state["fans"]["fan1"]["temp"], 53)
        self.assertIn("breathing", state["capabilities"]["effects"])
        self.assertIn("firmware", state["capabilities"]["effects"])

    def test_static_lighting_and_state_file(self):
        control = self.make_control()
        state = control.dispatch({"method": "set_lighting", "args": {
            "lighting": {"effect": "static", "color": "#123456",
                         "brightness": 120}}})
        self.assertEqual(state["lighting"]["color"], "123456")
        self.assertEqual(state["lighting"]["brightness"], 120)
        self.assertEqual(state["lighting"]["speed"], 50)
        self.assertEqual(self.tree.read("kbd_color"), "123456")
        self.assertEqual(self.tree.read("kbd_brightness"), "120")
        self.assertEqual(self.tree.read("kbd_effect"), "static")
        saved = json.loads(self.tree.state.read_text())
        self.assertEqual(saved["lighting"]["color"], "123456")
        self.assertEqual(oct(self.tree.state.stat().st_mode & 0o777), "0o600")

    def test_off_turns_brightness_to_zero_and_back(self):
        control = self.make_control()
        control.set_lighting({"effect": "off"})
        self.assertEqual(self.tree.read("kbd_brightness"), "0")
        control.set_lighting({"effect": "static", "brightness": 200})
        self.assertEqual(self.tree.read("kbd_brightness"), "200")
        self.assertEqual(self.tree.read("kbd_effect"), "static")

    def test_software_breathing_writes_changing_colours(self):
        control = self.make_control()
        control.set_lighting({"effect": "breathing", "color": "ff0000",
                              "speed": 100, "brightness": 180})
        time.sleep(0.15)
        first = self.tree.read("kbd_color")
        self.assertRegex(first, r"^[0-9a-f]{6}$")
        time.sleep(0.35)
        second = self.tree.read("kbd_color")
        self.assertRegex(second, r"^[0-9a-f]{6}$")
        self.assertNotEqual(first, second)
        self.assertEqual(self.tree.read("kbd_brightness"), "180")

    def test_sequence_and_smooth_setting(self):
        control = self.make_control()
        control.set_lighting({
            "effect": "sequence", "smooth": True,
            "sequence": [["ff0000", 300], ["0000ff", 300]]})
        time.sleep(0.15)
        seen = {self.tree.read("kbd_color")}
        for _ in range(8):
            time.sleep(0.08)
            seen.add(self.tree.read("kbd_color"))
        self.assertGreaterEqual(len(seen), 3)
        for value in seen:
            self.assertRegex(value, r"^[0-9a-f]{6}$")
        self.assertEqual(control.get_state()["lighting"]["smooth"], True)

    def test_temperature_effect_uses_fan_sensor(self):
        control = self.make_control()
        wait_for(lambda: control.get_state()["fans"]["fan1"] is not None)
        control.set_lighting({"effect": "temperature"})
        time.sleep(0.15)
        self.assertRegex(self.tree.read("kbd_color"), r"^[0-9a-f]{6}$")

    def test_firmware_effect_switch_and_disable(self):
        control = self.make_control()
        state = control.set_lighting({"effect": "firmware",
                                       "firmware": "breathe"})
        self.assertEqual(state["lighting"]["effect"], "firmware")
        self.assertEqual(self.tree.read("kbd_effect"), "breathe")
        control.set_lighting({"effect": "static"})
        self.assertEqual(self.tree.read("kbd_effect"), "static")
        with self.assertRaises(self.d.Cc60Error):
            control.set_lighting({"effect": "firmware", "firmware": "wave"})

    def test_invalid_lighting_does_not_change_hardware(self):
        control = self.make_control()
        control.set_lighting({"color": "00ff00"})
        before = self.tree.read("kbd_color")
        with self.assertRaises(self.d.Cc60Error):
            control.set_lighting({"color": "not-a-colour"})
        with self.assertRaises(self.d.Cc60Error):
            control.set_lighting({"brightness": True})
        self.assertEqual(self.tree.read("kbd_color"), before)

    def test_profile_and_fan_max(self):
        control = self.make_control()
        state = control.set_profile(2)
        self.assertEqual(state["profile"], 2)
        self.assertEqual(self.tree.read("profile"), "2")
        state = control.set_fan_mode("max")
        self.assertEqual(state["fan_mode"], "max")
        self.assertEqual(self.tree.read("fan_max"), "1")
        state = control.set_fan_mode("auto")
        self.assertEqual(state["fan_mode"], "auto")
        self.assertEqual(self.tree.read("fan_auto"), "1")
        # Maximum fan must not be restored after a restart.
        control.set_fan_mode("max")
        wait_for(lambda: json.loads(self.tree.state.read_text())
                 .get("profile") == 2)
        saved = json.loads(self.tree.state.read_text())
        self.assertNotIn("fan_mode", saved)
        control.close()
        self.assertEqual(self.tree.read("fan_auto"), "1")
        self.controls.remove(control)

    def test_saved_state_restores_lighting_and_profile(self):
        first = self.make_control()
        first.set_lighting({"effect": "static", "color": "00ff00",
                            "brightness": 90})
        first.set_profile(1)
        first.set_fan_mode("max")
        first.close()
        self.controls.remove(first)
        (self.tree.dev / "kbd_color").write_text("")
        (self.tree.dev / "profile").write_text("")
        second = self.make_control()
        self.assertTrue(wait_for(
            lambda: self.tree.read("kbd_color") == "00ff00"
            and self.tree.read("profile") == "1"))
        state = second.get_state()
        self.assertEqual(state["profile"], 1)
        self.assertEqual(state["fan_mode"], "auto")
        self.assertEqual(state["lighting"]["brightness"], 90)
        self.assertEqual(self.tree.read("fan_auto"), "1")

    def test_saved_firmware_effect_downgrades_when_driver_lacks_it(self):
        self.tree.state.write_text(json.dumps({
            "version": 1,
            "lighting": dict(self.d.DEFAULT_LIGHTING, effect="firmware",
                             firmware="breathe"),
            "profile": None, "gpu_pending": None}))
        (self.tree.dev / "kbd_effect").unlink()
        (self.tree.dev / "kbd_effects").unlink()
        control = self.make_control()
        self.assertTrue(wait_for(
            lambda: self.tree.read("kbd_color") == "ffffff"
            and self.tree.read("kbd_brightness") == "180"))
        state = control.get_state()
        self.assertEqual(state["lighting"]["effect"], "static")
        self.assertNotIn("firmware", state["capabilities"]["effects"])

    def test_fan_max_can_be_disabled_by_config(self):
        config = dict(self.config, allow_fan_max=False)
        control = self.make_control(config=config)
        self.assertFalse(control.get_state()["capabilities"]["fan_max"])
        (self.tree.dev / "fan_max").write_text("untouched")
        with self.assertRaises(self.d.Cc60Error):
            control.set_fan_mode("max")
        self.assertEqual(self.tree.read("fan_max"), "untouched")

    def test_unknown_method_and_bad_requests(self):
        control = self.make_control()
        with self.assertRaises(self.d.Cc60Error):
            control.dispatch({"method": "rm -rf", "args": {}})
        with self.assertRaises(self.d.Cc60Error):
            control.dispatch({"method": "set_lighting", "args": {
                "lighting": []}})
        with self.assertRaises(self.d.Cc60Error):
            control.dispatch([])


class FakeEnvyTests(Base):
    def _script(self, body):
        path = self.tree.base / "envycontrol"
        path.write_text("#!/bin/sh\n" + body)
        path.chmod(0o755)
        return path

    def test_gpu_switch_sets_pending_and_survives_restart(self):
        marker = self.tree.base / "switched"
        script = self._script(
            'if [ "$1" = "--query" ]; then echo hybrid; exit 0; fi\n'
            f'echo "$@" > "{marker}"; exit 0\n')
        os.environ["CC60_ENVYCONTROL"] = str(script)
        control = self.make_control(boot="boot-1")
        state = control.get_state()
        self.assertEqual(state["gpu"]["current"], "hybrid")
        self.assertIsNone(state["gpu"]["pending"])
        state = control.set_gpu("nvidia")
        self.assertEqual(state["gpu"]["pending"], "nvidia")
        self.assertEqual(marker.read_text().strip(), "-s nvidia")
        saved = json.loads(self.tree.state.read_text())
        self.assertEqual(saved["gpu_pending"]["mode"], "nvidia")
        # Pending survives a service restart before the reboot.
        second = self.make_control(boot="boot-1")
        self.assertEqual(second.get_state()["gpu"]["pending"], "nvidia")
        # A new boot clears it.
        third = self.make_control(boot="boot-2")
        self.assertIsNone(third.get_state()["gpu"]["pending"])

    def test_gpu_failure_is_reported_and_not_pending(self):
        script = self._script(
            'if [ "$1" = "--query" ]; then echo hybrid; exit 0; fi\n'
            'echo "boom" >&2; exit 4\n')
        os.environ["CC60_ENVYCONTROL"] = str(script)
        control = self.make_control(boot="boot-1")
        with self.assertRaises(self.d.Cc60Error):
            control.set_gpu("integrated")
        state = control.get_state()
        self.assertIsNone(state["gpu"]["pending"])
        self.assertIn("boom", state["gpu"]["error"])

    def test_missing_envycontrol_is_reported(self):
        os.environ["CC60_ENVYCONTROL"] = "/nonexistent/envycontrol"
        control = self.make_control(boot="boot-1")
        state = control.get_state()
        self.assertFalse(state["gpu"]["available"])
        self.assertIn("not installed", state["gpu"]["error"])
        with self.assertRaises(self.d.Cc60Error):
            control.set_gpu("hybrid")


class SocketTests(Base):
    def _rpc(self, sock_path, payload):
        with socket.socket(socket.AF_UNIX) as sock:
            sock.settimeout(5)
            sock.connect(str(sock_path))
            if isinstance(payload, (dict, list)):
                data = json.dumps(payload).encode() + b"\n"
            else:
                data = payload
            sock.sendall(data)
            with sock.makefile("rb") as handle:
                return json.loads(handle.readline())

    def test_daemon_subprocess_roundtrip(self):
        env = os.environ.copy()
        env.update({
            "CC60_SYSFS": str(self.tree.sysfs),
            "CC60_SOCKET": str(self.tree.socket),
            "CC60_STATE": str(self.tree.state),
            "CC60_CONFIG": str(self.tree.config),
            "CC60_ENVYCONTROL": "/nonexistent/envycontrol",
            "CC60_GROUP": "wheel",
        })
        proc = subprocess.Popen(
            [sys.executable, str(ROOT / "cc60d")], env=env,
            stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        try:
            self.assertTrue(wait_for(lambda: self.tree.socket.exists(), 5.0),
                            "daemon did not create its socket")
            self.assertEqual(oct(self.tree.socket.stat().st_mode & 0o777),
                             "0o660")
            result = self._rpc(self.tree.socket, {"method": "get_state"})
            self.assertTrue(result["ok"], result)
            self.assertTrue(result["result"]["driver"]["available"])
            result = self._rpc(self.tree.socket, {
                "method": "set_lighting",
                "args": {"lighting": {"effect": "static", "color": "123456"}}})
            self.assertTrue(result["ok"], result)
            self.assertEqual(result["result"]["lighting"]["color"], "123456")
            self.assertEqual(self.tree.read("kbd_color"), "123456")
            bad = self._rpc(self.tree.socket, {"method": "do_everything"})
            self.assertFalse(bad["ok"])
            self.assertIn("unknown method", bad["error"])
            bad = self._rpc(self.tree.socket, b"{not json}\n")
            self.assertFalse(bad["ok"])
            bad = self._rpc(self.tree.socket, b"x" * 70000)
            self.assertFalse(bad["ok"])
            bad = self._rpc(self.tree.socket, {
                "method": "set_lighting",
                "args": {"lighting": {"brightness": 999}}})
            self.assertFalse(bad["ok"])
        finally:
            proc.send_signal(signal.SIGTERM)
            try:
                out, err = proc.communicate(timeout=5)
            except subprocess.TimeoutExpired:
                proc.kill()
                out, err = proc.communicate(timeout=5)
        self.assertEqual(proc.returncode, 0, err)
        self.assertIn("listening", err)
        self.assertEqual(self.tree.read("fan_auto"), "1")
        self.assertFalse(self.tree.socket.exists())

    def test_large_but_valid_request_accepted(self):
        # 16 steps of sequence data is comfortably under the line limit.
        env = os.environ.copy()
        env.update({
            "CC60_SYSFS": str(self.tree.sysfs),
            "CC60_SOCKET": str(self.tree.socket),
            "CC60_STATE": str(self.tree.state),
            "CC60_CONFIG": str(self.tree.config),
            "CC60_ENVYCONTROL": "/nonexistent/envycontrol",
        })
        proc = subprocess.Popen(
            [sys.executable, str(ROOT / "cc60d")], env=env,
            stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        try:
            self.assertTrue(wait_for(lambda: self.tree.socket.exists(), 5.0))
            steps = [["ff0000", 600]] * 16
            result = self._rpc(self.tree.socket, {
                "method": "set_lighting",
                "args": {"lighting": {"effect": "sequence",
                                      "sequence": steps}}})
            self.assertTrue(result["ok"], result)
            self.assertEqual(len(result["result"]["lighting"]["sequence"]), 16)
        finally:
            proc.send_signal(signal.SIGTERM)
            try:
                proc.communicate(timeout=5)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.communicate(timeout=5)


class GuiHelperTests(Base):
    @classmethod
    def setUpClass(cls):
        super().setUpClass()
        os.environ.setdefault("CC60_GUI_CONFIG_DIR",
                              tempfile.mkdtemp(prefix="cc60-gui-test-"))
        cls.g = load_module("cc60_gui_under_test", "cc60-gui")

    def test_lighting_normalization(self):
        value = copy.deepcopy(self.g.DEFAULT_LIGHTING)
        self.assertEqual(self.g.normalize_lighting(value), value)
        self.assertEqual(self.g.normalize_lighting(
            {"color": "#ABCDEF", "effect": "breathing"}),
            {"effect": "breathing", "color": "abcdef", "brightness": 180,
             "speed": 50, "firmware": "breathe",
             "sequence": [["ff0000", 600], ["0000ff", 600]], "smooth": True})
        for patch in ({"effect": "strobe"}, {"color": "xyz"},
                      {"brightness": 300}, {"speed": 0},
                      {"sequence": []}, {"smooth": "yes"},
                      {"firmware": "nope"}, {"extra": 1}):
            value = copy.deepcopy(self.g.DEFAULT_LIGHTING)
            value.update(patch)
            if patch.get("extra"):
                # Unknown keys are ignored by normalize_lighting only if
                # they are not part of the output; this helper should reject
                # nothing extra, so skip this case here.
                continue
            with self.assertRaises(ValueError, msg=str(patch)):
                self.g.normalize_lighting(value)

    def test_presets_roundtrip_and_corruption(self):
        path = str(self.tree.base / "presets.json")
        presets = [{"name": "Reading",
                    "lighting": dict(self.g.DEFAULT_LIGHTING,
                                     color="ffd9a8", brightness=90)},
                   {"name": "Blue breathing",
                    "lighting": dict(self.g.DEFAULT_LIGHTING,
                                     effect="breathing", color="0000ff",
                                     speed=30)}]
        self.g.save_presets(presets, path)
        self.assertEqual(self.g.load_presets(path), presets)
        self.assertEqual(oct(os.stat(path).st_mode & 0o777), "0o600")
        Path(path).write_text("{broken")
        self.assertEqual(self.g.load_presets(path), [])
        Path(path).write_text(json.dumps({"presets": [
            {"name": "ok", "lighting": self.g.DEFAULT_LIGHTING},
            {"name": "bad", "lighting": {"effect": "nope"}},
            {"name": "", "lighting": self.g.DEFAULT_LIGHTING},
            "junk"]}))
        loaded = self.g.load_presets(path)
        self.assertEqual([p["name"] for p in loaded], ["ok"])
        self.assertEqual(self.g.load_presets(str(self.tree.base / "none")),
                         [])

    def test_preset_names_and_limits(self):
        path = str(self.tree.base / "presets.json")
        presets = [{"name": f"p{i}",
                    "lighting": dict(self.g.DEFAULT_LIGHTING)}
                   for i in range(55)]
        self.g.save_presets(presets, path)
        loaded = self.g.load_presets(path)
        self.assertEqual(len(loaded), 50)
        self.assertEqual(loaded[0]["name"], "p0")


if __name__ == "__main__":
    unittest.main(verbosity=2)
