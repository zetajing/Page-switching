"""执行基础轴块的真实 ST 条件，检查使能、运动参数和停车之间的边界。"""

from pathlib import Path
from types import SimpleNamespace as NS
import re
import unittest
from plc_source import expand_axis_checks, extract_manual_permission, pou_source
import xml.etree.ElementTree as ET
from verify_upload_assembly import StBranch
from verify_virtual_config import AxisConfigFixture

ROOT = Path(__file__).resolve().parents[1]


class AxisEnableChecks(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        source = pou_source(ROOT / 'axis_4/POUs/ManualControl_手动控制/FB_AxisControl.TcPOU')
        source = re.sub(r'//[^\n]*', '', source).replace('1.0E12', 'cLimit')

        def assignment(name):
            return re.search(r'\b' + name + r'\s*:=.*?;', source, re.S)[0]

        def argument(block, name, following):
            return re.search(block + r'\s*\(.*?\b' + name + r'\s*:=\s*(.*?),\s*'
                             + following + r'\s*:=', source, re.S)[1]

        # 退限位期间还要检查最终发给 MC_Jog 的方向。
        start = source.index('IF NOT xManual OR fbHome.Busy')
        cls.jog = StBranch(source[start:source.index('fbJog(', start)])
        cls.program = StBranch('\n'.join([
            assignment('xPositionValid'), assignment('xConfigValid'),
            re.search(r'lrStopDeceleration := 0;.*?END_IF', source, re.S)[0],
            assignment('xHoldPower'),
            'xEnable := ' + argument('fbPower', 'Enable', 'Enable_Positive') + ';',
            'xPositive := ' + argument('fbPower', 'Enable_Positive', 'Enable_Negative') + ';',
            'xNegative := ' + argument('fbPower', 'Enable_Negative', 'Override') + ';',
            assignment('xStopRequest'),
            'xStopExecute := ' + argument('fbStop', 'Execute', 'Deceleration') + ';',
            extract_manual_permission(source)]))

    def fixture(self, configured=True):
        config = NS(lrMinPosition=-10, lrMaxPosition=10, lrMaxVelocity=5,
                    lrMaxAcceleration=10, lrStopDeceleration=5)
        if not configured:
            config = NS(**{name: 0 for name in vars(config)})
        return dict(Config=config, cLimit=1.0E12,
                    Axis=NS(Status=NS(Moving=False, IoDataInvalid=False, Error=False,
                                      ExtSetPointGenEnabled=False), NcToPlc=NS(ActPos=0)),
                    Data=NS(xStart=True, xStop=False, reset=False),
                    xPermit=True, xGroupBusy=False,
                    xPositiveLimit=False, xNegativeLimit=False,
                    sensor_home=NS(is_aborting=False, can_release_limit_stop=False),
                    fbPower=NS(Status=True), fbStop=NS(Busy=False, Done=False, Error=False),
                    fbJog=NS(Busy=False), fbHome=NS(Busy=False), fbReset=NS(Busy=False))

    def test_zero_parameters_allow_enable_without_motion_or_stop_lock(self):
        values = self.fixture(configured=False)
        for enabled in (False, True):
            values['fbPower'].Status = enabled
            self.program.run(values)
            self.assertTrue(values['xEnable'])
            self.assertTrue(values['xPositive'] and values['xNegative'])
            self.assertFalse(values['xConfigValid'] or values['xManual'])
            self.assertFalse(values['xStopRequest'] or values['xStopExecute'])

    def test_global_debug_defaults_pass_manual_feedback_and_trajectory_checks(self):
        # 执行独立配置块后再检查全局参数，不依赖下载时的变量声明初值。
        fixture = AxisConfigFixture(ROOT)
        fixture.scan()
        configs = fixture.motion.aConfig[1:]
        self.assertEqual(len(configs), 4)
        feedback_path = ROOT / 'axis_4/POUs/Feedback_反馈/FB_HmiFeedback.TcPOU'
        summary = ET.parse(feedback_path).findtext("./POU/Implementation/ST")
        feedback = expand_axis_checks(feedback_path, summary)
        monitor_check = re.search(r'GVL_HMI.stMonitor.xConfigValid\s*:=\s*'
                                  r'(GVL_HMI.stMonitor.xConfigValid\s+AND.*?);', feedback, re.S)[1]
        trajectory = pou_source(ROOT / 'axis_4/POUs/Trajectory_点位与轨迹/FB_FourAxisTrajectory.TcPOU')
        trajectory_check = re.search(r'xAxisConfigValid\s*:=\s*(\(aConfig\[i\].lrMinPosition.*?);', trajectory, re.S)[1]
        for axis, config in enumerate(configs, 1):
            values = self.fixture()
            values['Config'] = config
            self.program.run(values)
            self.assertTrue(values['xConfigValid'] and values['xManual'])
            values['GVL_HMI'] = NS(stMonitor=NS(xConfigValid=True))
            values['GVL_motion'] = fixture.motion
            values['nAxis'] = axis
            values['aConfig'], values['i'] = fixture.motion.aConfig, axis
            self.assertTrue(StBranch.value(' '.join(monitor_check.split()), values))
            self.assertTrue(StBranch.value(' '.join(trajectory_check.split()), values))
        axis_source = ET.parse(ROOT / 'axis_4/POUs/ManualControl_手动控制/FB_AxisControl.TcPOU').findtext('.//ST')
        self.assertNotRegex(axis_source, r'\bConfig\.\w+\s*:=')

    def test_authority_permit_io_and_enable_request_still_gate_new_enable(self):
        for condition in ('permit', 'io', 'request'):
            values = self.fixture(configured=False)
            values['fbPower'].Status = False
            if condition == 'permit':
                values['xPermit'] = False
            elif condition == 'io': values['Axis'].Status.IoDataInvalid = True
            else: values['Data'].xStart = False
            self.program.run(values)
            self.assertFalse(values['xEnable'], condition)

    def test_main_connects_each_axis_to_the_current_scan_inputs(self):
        # 逐轴检查接线和顺序，避免漏接输入或让 FB 再去读全局状态。
        main = ET.parse(ROOT / 'axis_4/POUs/MAIN.TcPOU')
        scan = main.findtext('./POU/Implementation/ST')
        self.assertLess(scan.index('A04_TrajectoryControl();'), scan.index('A05_ManualAxes();'))
        manual = main.findtext(".//Action[@Name='A05_ManualAxes']/Implementation/ST")
        manual = re.sub(r'//[^\n]*', '', manual)
        permit = 'xAxisPermit := GVL_motion.xMotionPermit AND GVL_control.xCanCommand;'
        self.assertEqual(manual.count('xAxisPermit :='), 1)
        self.assertLess(manual.index(permit), manual.index('fbAxis1('))
        calls = re.findall(r'\bfbAxis([1-4])\(([^;]+)\);', manual)
        self.assertEqual([axis for axis, _ in calls], ['1', '2', '3', '4'])
        for axis, arguments in calls:
            with self.subTest(axis=axis):
                self.assertIn(f'Axis := GVL_sy.axis[{axis}]', arguments)
                self.assertIn('xPermit := xAxisPermit,', arguments)
                self.assertIn('xGroupBusy := GVL_motion.xBusy', arguments)
                self.assertIn(f'sensor_home_settings := GVL_motion.aSensorHome[{axis}]', arguments)
        source = pou_source(ROOT / 'axis_4/POUs/ManualControl_手动控制/FB_AxisControl.TcPOU')
        self.assertIn('HomingMode := MC_Direct, bCalibrationCam := xHomeSensor', source)
        axis = ET.parse(ROOT / 'axis_4/POUs/ManualControl_手动控制/FB_AxisControl.TcPOU')
        sensor = axis.findtext("./POU/Method[@Name='UpdateSensorHome']/Implementation/ST")
        self.assertIn('home_velocity := Config.lrHomeVelocity', sensor)
        self.assertNotRegex(re.sub(r'//[^\n]*', '', source), r'\bGVL_')

    def test_position_limits_remain_active_when_only_speed_is_missing(self):
        values = self.fixture()
        values['Config'].lrMaxVelocity = 0
        for position, positive, negative in ((-10, True, False), (0, True, True), (10, False, True)):
            values['Axis'].NcToPlc.ActPos = position
            self.program.run(values)
            self.assertTrue(values['xEnable'])
            self.assertEqual((values['xPositive'], values['xNegative']), (positive, negative))
            self.assertFalse(values['xManual'])
        values['xPositiveLimit'] = values['xNegativeLimit'] = True
        self.program.run(values)
        self.assertFalse(values['xPositive'] or values['xNegative'])
        self.assertTrue(values['xStopRequest'])

    def test_parameter_loss_during_motion_still_requests_stop(self):
        for active in ('Moving', 'Jog', 'Home'):
            values = self.fixture(configured=False)
            if active == 'Moving': values['Axis'].Status.Moving = True
            elif active == 'Jog': values['fbJog'].Busy = True
            else: values['fbHome'].Busy = True
            self.program.run(values)
            self.assertTrue(values['xStopRequest'] and values['xStopExecute'], active)
            self.assertFalse(values['xManual'])
            self.assertEqual(values['lrStopDeceleration'], 0)

    def test_stop_uses_valid_deceleration_or_documented_zero_fallback(self):
        for configured in (False, True):
            values = self.fixture(configured)
            values['Data'].xStop = True
            self.program.run(values)
            self.assertTrue(values['xStopExecute'])
            self.assertEqual(values['lrStopDeceleration'], 5 if configured else 0)
            values['xGroupBusy'] = True
            self.program.run(values)
            self.assertFalse(values['xStopExecute'], '轨迹占用时仍先由组控制退出')
            values['xGroupBusy'] = False
            values['Axis'].Status.ExtSetPointGenEnabled = True
            self.program.run(values)
            self.assertFalse(values['xStopExecute'])

    def test_sensor_home_only_releases_single_limit_stop_for_inward_jog(self):
        values = self.fixture()
        values['xNegativeLimit'] = True
        self.program.run(values)
        self.assertTrue(values['xStopExecute'])
        values['sensor_home'].can_release_limit_stop = True
        self.program.run(values)
        self.assertFalse(values['xStopExecute'])
        # 寻原占用期间模拟手动反向按钮保持，最终方向只能来自寻原块。
        values.update(is_sensor_home_active=True, xJogArmed=True)
        values['Data'] = NS(xStop=False, xStart=True, reset=False, gohome=False,
                            jogz=False, jogf=True, lrJogSpeed=2)
        values['sensor_home'] = NS(is_aborting=False, can_release_limit_stop=True,
                                   is_jog_forward=True, is_jog_backward=False, jog_speed=1)
        self.jog.run(values)
        self.assertFalse(values['xJogArmed'] or values['is_jog_backward'])
        self.assertTrue(values['is_jog_forward'])
        self.assertEqual(values['lrJogVelocity'], 1)
        # 停车请求已经撤销，但 MC_Stop 仍锁轴时，两个方向都不能输出。
        values['fbStop'].Busy = True
        self.jog.run(values)
        self.assertFalse(values['xCanHomeJog'] or values['xCanManualJog'])
        self.assertFalse(values['is_jog_forward'] or values['is_jog_backward'])
        values['fbStop'].Busy = False
        values['Data'].xStop = True
        self.program.run(values)
        self.assertTrue(values['xStopExecute'])
        self.jog.run(values)
        self.assertFalse(values['is_jog_forward'] or values['is_jog_backward'])
        values['Data'].xStop = False
        values['xPositiveLimit'] = True
        values['sensor_home'].can_release_limit_stop = False
        self.program.run(values)
        self.assertTrue(values['xStopExecute'])

    def test_power_is_held_until_deceleration_finishes_then_disable_is_allowed(self):
        values = self.fixture(configured=False)
        values['Data'].xStart = False
        values['Axis'].Status.Moving = True
        self.program.run(values)
        self.assertTrue(values['xHoldPower'] and values['xEnable'] and values['xStopExecute'])
        values['Axis'].Status.Moving = False
        values['fbStop'].Busy = True
        self.program.run(values)
        self.assertTrue(values['xHoldPower'] and values['xEnable'])
        values['fbStop'].Done = True
        self.program.run(values)
        self.assertFalse(values['xHoldPower'] or values['xEnable'])


if __name__ == '__main__':
    unittest.main(verbosity=2)
