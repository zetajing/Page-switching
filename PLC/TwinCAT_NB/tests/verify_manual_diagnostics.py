"""执行 PLC 手动诊断分支与发布逻辑，核对原因码、有效性和四轴对应。"""
from pathlib import Path
import re
from types import SimpleNamespace as NS
import unittest
import xml.etree.ElementTree as ET

from verify_upload_assembly import StBranch
from plc_source import extract_manual_permission


AXIS_PROJECT = Path(__file__).resolve().parents[1] / "axis_4"


def without_comments(source):
    return re.sub(r"//[^\n]*", "", source)


class SimulationFeedbackChecks(unittest.TestCase):
    def test_manual_diagnostic_symbols_are_consistent(self):
        declaration = ET.parse(AXIS_PROJECT / "GVLs/GVL_HMI.TcGVL").findtext(".//Declaration")
        for name in ("ST_ManualAxisDiagnostic", "ST_ManualDiagnostics"):
            self.assertEqual((AXIS_PROJECT / "DUTs" / (name + ".TcDUT")).exists(),
                             "stManualDiagnostics" in declaration)


@unittest.skipUnless((AXIS_PROJECT / "DUTs/ST_ManualDiagnostics.TcDUT").exists(),
                     "工程 B 未包含扩展手动诊断帧，保留原工程的诊断用例")
class ManualDiagnosticsChecks(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        axis = ET.parse(AXIS_PROJECT / "POUs/ManualControl_手动控制/FB_AxisControl.TcPOU")
        source = axis.findtext("./POU/Implementation/ST")
        # 提取真实手动许可及原因分支，运动块的状态在测试里作为输入。
        permit = re.search(r"\bxPermit := .*?;", source)[0]
        common = extract_manual_permission(source)
        jog = source[source.index("IF NOT xManual OR fbHome.Busy"):source.index("// 8. jogz 正向")]
        cls.program = StBranch(without_comments(permit + "\n" + common + jog))
        feedback = ET.parse(AXIS_PROJECT / "POUs/Feedback_反馈/FB_HmiFeedback.TcPOU")
        source = feedback.findtext("./POU/Implementation/ST")
        cls.publish = StBranch(without_comments(source[source.index("// 7. 手动诊断"):]))
        cls.publish_axis = StBranch(without_comments(
            feedback.findtext("./POU/Method[@Name='PublishManualAxis']/Implementation/ST")))

    @staticmethod
    def fixture():
        return dict(
            Data=NS(jogz=True, jogf=False, gohome=False, reset=False, lrJogSpeed=1),
            Axis=NS(Status=NS(Error=False, IoDataInvalid=False, ExtSetPointGenEnabled=False)),
            Config=NS(lrMaxVelocity=2), xMotionPermit=True, xCanCommand=True,
            xGroupBusy=False, xConfigValid=True, is_sensor_home_active=False,
            xPositiveLimit=False, xNegativeLimit=False, xStopRequest=False, xJogArmed=True,
            fbPower=NS(Status=True, Enable_Positive=True, Enable_Negative=True),
            fbStop=NS(Busy=False), fbReset=NS(Busy=False), fbHome=NS(Busy=False),
        )

    def test_block_reason_codes_and_manual_permission(self):
        cases = (
            (0, {}),
            (1, {"Axis.Status.IoDataInvalid": True}),
            (2, {"Axis.Status.Error": True}),
            (3, {"xCanCommand": False}),
            (3, {"xCanCommand": False, "xMotionPermit": False}),
            (4, {"xMotionPermit": False}),
            (5, {"xConfigValid": False}),
            (6, {"xGroupBusy": True}),
            (6, {"Axis.Status.ExtSetPointGenEnabled": True}),
            (7, {"xNegativeLimit": True, "xStopRequest": True}),
            (8, {"fbPower.Status": False}),
            (9, {"xStopRequest": True}),
            (9, {"fbStop.Busy": True}),
            (10, {"fbReset.Busy": True}),
            (10, {"Data.reset": True}),
            (11, {"fbHome.Busy": True}),
            (11, {"Data.gohome": True}),
            (11, {"is_sensor_home_active": True}),
            (12, {"xJogArmed": False}),
            (13, {"Data.jogf": True}),
            (14, {"Data.lrJogSpeed": 3}),
            (15, {"fbPower.Enable_Positive": False}),
            (15, {"Data.jogz": False, "Data.jogf": True, "fbPower.Enable_Negative": False}),
        )
        for code, changes in cases:
            with self.subTest(code=code, changes=changes):
                values = self.fixture()
                for name, value in changes.items():
                    parts = name.split(".")
                    if len(parts) == 1:
                        values[name] = value
                        continue
                    target = values[parts[0]]
                    for member in parts[1:-1]:
                        target = getattr(target, member)
                    setattr(target, parts[-1], value)
                self.program.run(values)
                self.assertEqual(values["Data"].nJogBlockReason, code)
                self.assertEqual(values["Data"].xFeedbackValid, code != 1)
                self.assertEqual(values["xManual"], not 1 <= code <= 10)

    def test_idle_reports_only_persistent_conditions(self):
        values = self.fixture()
        values["Data"].jogz = False
        values["Data"].lrJogSpeed = 0
        values["fbPower"].Enable_Positive = False
        self.program.run(values)
        self.assertEqual(values["Data"].nJogBlockReason, 0)

        values["xStopRequest"] = True
        self.program.run(values)
        self.assertEqual(values["Data"].nJogBlockReason, 9)

        values["Axis"].Status.IoDataInvalid = True
        self.program.run(values)
        self.assertEqual(values["Data"].nJogBlockReason, 1)

    def test_frame_layout_and_publish_all_axes(self):
        def fields(name):
            source = ET.parse(AXIS_PROJECT / f"DUTs/{name}.TcDUT").findtext("./DUT/Declaration")
            self.assertIn("{attribute 'pack_mode' := '1'}", source)
            body = without_comments(source.split("STRUCT", 1)[1].split("END_STRUCT", 1)[0])
            return re.findall(r"(\w+)\s*:\s*(\w+);", body)

        names = [f"Axis{i}" for i in range(1, 5)]
        axis_fields = fields("ST_ManualAxisDiagnostic")
        self.assertEqual(axis_fields, [
            ("xMoving", "BOOL"), ("xFeedbackValid", "BOOL"), ("nJogBlockReason", "UINT"),
        ])
        frame_fields = fields("ST_ManualDiagnostics")
        self.assertEqual(frame_fields, [
            ("nVersion", "UINT"), ("nByteSize", "UINT"), ("udiHeartbeat", "UDINT"),
            *((name, "ST_ManualAxisDiagnostic") for name in names),
        ])
        sizes = {"BOOL": 1, "UINT": 2, "UDINT": 4}
        sizes["ST_ManualAxisDiagnostic"] = sum(sizes[kind] for _, kind in axis_fields)
        frame_size = sum(sizes[kind] for _, kind in frame_fields)
        self.assertEqual(frame_size, 24)

        valid = (True, True, False, True)
        moving = (True, False, True, True)
        reasons = (0, 8, 1, 6)
        axes = NS(**{
            name: NS(xFeedbackValid=is_valid, xMotorRun=is_moving, nJogBlockReason=reason)
            for name, is_valid, is_moving, reason in zip(names, valid, moving, reasons)
        })
        frame = NS(**{name: NS() for name in names})
        self.publish.run(dict(
            GVL_HMI=NS(stMonitor=NS(udiHeartbeat=400), stManualDiagnostics=frame),
            GVL_axis=axes, SIZEOF=lambda _: frame_size,
            PublishManualAxis=lambda **args: self.publish_axis.run(args),
        ))
        self.assertEqual((frame.nVersion, frame.nByteSize, frame.udiHeartbeat), (1, 24, 400))
        for index, name in enumerate(names):
            axis = getattr(frame, name)
            self.assertEqual((axis.xFeedbackValid, axis.xMoving, axis.nJogBlockReason),
                             (valid[index], valid[index] and moving[index], reasons[index]))


if __name__ == "__main__":
    unittest.main(verbosity=2)
