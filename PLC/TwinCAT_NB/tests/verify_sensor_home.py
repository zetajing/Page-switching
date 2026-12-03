"""离线执行实际 CASE 和方法，模拟传感器与运动块反馈。"""
from pathlib import Path
import re
from types import SimpleNamespace as NS
import unittest
import xml.etree.ElementTree as ET

from verify_upload_assembly import StBranch


class MethodReturn(Exception):
    """模拟 ST 的 RETURN 只结束当前方法。"""


def raise_method_return():
    raise MethodReturn


def parse_statements(source):
    source = re.sub(r"//[^\n]*", "", source).replace("T#0MS", "0")
    return StBranch(source.replace("RETURN;", "ReturnFromMethod();"))


class Watchdog:
    Q = False

    def __call__(self, **inputs):
        # 测试只模拟到时输出，定时由 TwinCAT 的 TON 执行。
        if not inputs["IN"]:
            self.Q = False


class SensorHome:
    def __init__(self, approach_direction=1):
        project = Path(__file__).resolve().parents[1] / "axis_4"
        path = project / "POUs/ManualControl_手动控制/FB_SensorHome.TcPOU"
        block = ET.parse(path).find("POU")
        source = block.findtext("./Implementation/ST")
        before, source = source.split("CASE state OF", 1)
        case, after = source.split("END_CASE", 1)
        self.before = parse_statements(before)
        self.after = parse_statements(after)
        branches = re.split(r"(?m)^\s*([A-Z_]+):\s*", case)
        constants = re.findall(r"\b([A-Z_]+) : \w+ := ([^;]+);", block.findtext("Declaration"))
        self.values = {name: self.parse_constant(value) for name, value in constants}
        self.states = {self.values[name]: parse_statements(body)
                       for name, body in zip(branches[1::2], branches[2::2])}
        self.methods = {method.get("Name"): parse_statements(method.findtext("./Implementation/ST"))
                        for method in block.findall("Method")}
        self.watchdog = Watchdog()
        self.values.update(dict(
            state=0, error_id=0, active_timeout=0, is_start=False, is_reset=False,
            is_cancelled=False, is_stopped=True, is_stop_locked=False,
            is_jogging=False, is_homed=True,
            is_reference_done=False, has_reference_error=False, is_standard_home_done=False,
            is_offset_done=False, has_offset_error=False, is_reference_incomplete=False,
            home_offset=0, position_tolerance=0.01, is_positive_limit=False,
            is_negative_limit=False, is_home_sensor=False, can_jog_forward=True,
            can_jog_backward=True, actual_position=10, max_velocity=5, home_velocity=1,
            min_position=-20, max_position=20, ABS=abs,
            settings=NS(approach_direction=approach_direction, max_travel=20,
                        search_timeout=4000), watchdog=self.watchdog,
            ReturnFromMethod=raise_method_return,
            StartSearch=lambda: self.run_method("StartSearch"),
            ResetReference=lambda: self.run_method("ResetReference"),
            CheckRun=lambda: self.run_method("CheckRun"),
            ProbeForCam=lambda: self.run_method("ProbeForCam"),
            ApproachCam=lambda: self.run_method("ApproachCam"),
            WaitForZero=lambda: self.run_method("WaitForZero"),
            ConfirmZero=lambda: self.run_method("ConfirmZero"),
            MoveOffset=lambda: self.run_method("MoveOffset"),
            WaitForOffsetStop=lambda: self.run_method("WaitForOffsetStop"),
            JogInDirection=lambda is_forward: self.run_method("JogInDirection", is_forward=is_forward),
            AbortSearch=lambda reason: self.run_method("AbortSearch", reason=reason),
        ))

    @staticmethod
    def parse_constant(value):
        if value.startswith("16#"):
            return int(value[3:], 16)
        return float(value)

    def run_method(self, name, **parameters):
        self.values.update(parameters)
        try:
            self.methods[name].run(self.values)
        except MethodReturn:
            return

    def scan(self, **feedback):
        self.values.update(feedback)
        self.before.run(self.values)
        self.states[self.values["state"]].run(self.values)
        self.after.run(self.values)
        return self.values

    def begin_probe(self, **feedback):
        self.scan(is_start=True, **feedback)
        self.scan(is_start=False)
        self.scan(is_reference_done=True, is_homed=False)
        return self.scan(is_reference_done=False)

    def begin_offset(self, home_offset):
        self.begin_probe(is_home_sensor=True, home_offset=home_offset)
        self.scan(is_home_sensor=False, is_stopped=False)
        self.scan(is_stopped=True)
        self.scan()
        self.scan(is_stopped=False, is_home_sensor=True, is_jogging=True)
        self.scan(is_stopped=True, is_jogging=False)
        self.scan()
        return self.scan(is_reference_done=True, is_homed=True, actual_position=0)


class SensorHomeChecks(unittest.TestCase):
    def test_home_speed_is_validated_and_held_during_search(self):
        for speed in (0, -1, 6, float("nan")):
            with self.subTest(speed=speed):
                values = SensorHome().scan(is_start=True, home_velocity=speed)
                self.assertEqual(values["error_id"], values["ERROR_SETTINGS"])
                self.assertFalse(values["is_busy"])

        home = SensorHome()
        values = home.begin_probe(home_velocity=5)
        self.assertEqual(values["jog_speed"], 5)
        values = home.scan(home_velocity=1)
        self.assertTrue(values["is_jog_backward"])
        self.assertEqual(values["jog_speed"], 5)

    def test_turn_after_cam_and_zero_only_after_stop(self):
        for direction in (-1, 1):
            with self.subTest(approach_direction=direction):
                home = SensorHome(direction)
                values = home.begin_probe()
                self.assertEqual(values["is_jog_backward"], direction == 1)
                home.scan(is_stopped=False, is_jogging=True, is_home_sensor=True)
                values = home.scan(is_home_sensor=False)
                self.assertEqual(values["state"], values["WAIT_TURN"])
                self.assertFalse(home.scan()["is_jog_forward"])
                home.scan(is_jogging=False, is_stopped=True)
                values = home.scan()
                self.assertEqual(values["is_jog_forward"], direction == 1)
                values = home.scan(is_stopped=False, is_jogging=True, is_home_sensor=True,
                                   actual_position=10 + direction / 4)
                self.assertFalse(values["is_jog_forward"] or values["is_jog_backward"])
                self.assertFalse(home.scan()["is_set_reference"])
                home.scan(is_stopped=True, is_jogging=False, actual_position=10 + direction / 2)
                values = home.scan()
                self.assertTrue(values["is_set_reference"])
                self.assertFalse(values["is_move_offset"])
                values = home.scan(is_reference_done=True, is_homed=True)
                self.assertFalse(values["is_busy"])
                self.assertFalse(values["is_reference_incomplete"])

    def test_moves_signed_offset_between_two_zero_requests(self):
        for home_offset in (-5, 5):
            with self.subTest(home_offset=home_offset):
                home = SensorHome()
                values = home.begin_offset(home_offset)
                self.assertTrue(values["is_set_reference"])
                self.assertTrue(values["is_reference_incomplete"])
                self.assertFalse(values["is_move_offset"])
                values = home.scan(is_reference_done=False, home_offset=12)
                self.assertTrue(values["is_move_offset"])
                self.assertFalse(values["is_set_reference"])
                self.assertEqual(values["offset_position"], home_offset)
                done = home.scan(is_offset_done=True, is_stopped=False,
                                 actual_position=home_offset)
                self.assertFalse(done["is_set_reference"])
                home.scan(is_stopped=True)
                values = home.scan()
                self.assertTrue(values["is_set_reference"])
                self.assertFalse(values["is_move_offset"])
                values = home.scan(is_reference_done=True, actual_position=0)
                self.assertFalse(values["is_busy"] or values["is_reference_incomplete"])

    def test_failed_offset_cannot_become_homed_by_alarm_reset(self):
        home = SensorHome()
        home.begin_offset(5)
        home.scan(is_reference_done=False)
        values = home.scan(is_stopped=False, is_positive_limit=True)
        self.assertEqual(values["error_id"], values["ERROR_OFFSET"])
        self.assertFalse(values["is_move_offset"] or values["is_set_reference"])
        home.scan(is_stopped=True)
        values = home.scan(is_reset=True)
        self.assertEqual(values["error_id"], 0)
        self.assertTrue(values["is_reference_incomplete"])

    def test_limit_turn_waits_for_stop_and_only_retreats_inwards(self):
        home = SensorHome()
        self.assertTrue(home.begin_probe()["is_jog_backward"])
        values = home.scan(is_negative_limit=True, is_stopped=False)
        self.assertFalse(values["is_jog_backward"] or values["is_jog_forward"])
        self.assertFalse(values["can_release_limit_stop"])
        self.assertFalse(home.scan()["is_jog_forward"])
        home.scan(is_stopped=True, can_jog_backward=False)
        values = home.scan()
        self.assertTrue(values["is_jog_forward"])
        self.assertFalse(values["is_jog_backward"])
        self.assertTrue(values["can_release_limit_stop"])
        values = home.scan(is_negative_limit=False, is_positive_limit=True, is_stopped=False)
        self.assertEqual(values["error_id"], values["ERROR_DIRECTION"])
        self.assertFalse(values["is_set_reference"] or values["is_jog_forward"])

    def test_start_at_limit_waits_for_stop_lock_before_reference_reset(self):
        home = SensorHome()
        home.scan(is_start=True, is_negative_limit=True, is_stop_locked=True)
        values = home.scan(is_start=False)
        self.assertTrue(values["can_release_limit_stop"])
        self.assertFalse(values["is_reset_reference"] or values["is_jog_forward"])
        values = home.scan(is_stop_locked=False)
        self.assertTrue(values["is_reset_reference"])
        self.assertFalse(values["is_jog_forward"])

    def test_start_on_cam_first_leaves_it(self):
        home = SensorHome()
        self.assertTrue(home.begin_probe(is_home_sensor=True)["is_jog_backward"])
        values = home.scan(is_home_sensor=False, is_stopped=False)
        self.assertEqual(values["state"], values["WAIT_TURN"])
        self.assertFalse(values["is_set_reference"])

    def test_rejects_bad_settings_and_conflicting_limits(self):
        home = SensorHome(approach_direction=0)
        values = home.scan(is_start=True)
        self.assertEqual(values["error_id"], values["ERROR_SETTINGS"])
        self.assertFalse(values["is_busy"] or values["is_reset_reference"])
        home = SensorHome()
        values = home.scan(is_start=True, is_positive_limit=True, is_negative_limit=True)
        self.assertEqual(values["error_id"], values["ERROR_SENSORS"])
        self.assertFalse(values["is_busy"] or values["is_reset_reference"])

    def test_cancel_timeout_and_travel_clear_motion_without_calibrating(self):
        for reason, feedback in (
            ("ERROR_CANCELLED", {"is_cancelled": True}),
            ("ERROR_TIMEOUT", {}),
            ("ERROR_TRAVEL", {"actual_position": -12}),
        ):
            with self.subTest(reason=reason):
                home = SensorHome()
                home.begin_probe()
                home.watchdog.Q = reason == "ERROR_TIMEOUT"
                values = home.scan(is_stopped=False, **feedback)
                self.assertEqual(values["error_id"], values[reason])
                self.assertTrue(values["is_aborting"])
                self.assertFalse(values["is_jog_forward"] or values["is_jog_backward"])
                self.assertFalse(values["is_set_reference"])
                self.assertFalse(home.scan(is_stopped=True)["is_busy"])


if __name__ == "__main__":
    unittest.main()
