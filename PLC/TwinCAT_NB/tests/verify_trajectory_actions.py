"""核对轨迹 Action 分派和整理前的执行语句；不替代 XAE 编译。"""
import hashlib
from pathlib import Path
import re
import tempfile
from types import SimpleNamespace as NS
import unittest
import xml.etree.ElementTree as ET
from verify_upload_assembly import StBranch
from plc_source import pou_source, resolve_state_constants

ROOT = Path(__file__).resolve().parents[1]
PATH = ROOT / 'axis_4/POUs/Trajectory_点位与轨迹/FB_FourAxisTrajectory.TcPOU'


class TrajectoryActionChecks(unittest.TestCase):
    def test_expanded_statements_match_trajectory_baseline(self):
        # 记录分段检查、同步取点和四轴 Execute 条件整理后的执行语句。
        source = re.sub(r'//[^\n]*|\(\*.*?\*\)', '', pou_source(PATH), flags=re.S)
        tokens = re.findall(r"'(?:''|[^'])*'|\w+|:=|<>|<=|>=|[^\s]", source)
        self.assertEqual(len(tokens), 3077)
        self.assertEqual(hashlib.sha256(' '.join(tokens).encode()).hexdigest(),
                         'c887e9485c890002092a2cfab5ec8f438d6aa5dd7c811548a3d6f2cf156eb7a6')

    def test_first_point_checks_actual_and_set_position_and_keeps_first_bad_axis(self):
        source = re.sub(r'//[^\n]*', '', pou_source(PATH))
        check = StBranch(source[source.index('\n15:') + 4:source.index('\n20:')])
        for position in ('ActPos', 'SetPos'):
            axes = {axis: NS(NcToPlc=NS(ActPos=10, SetPos=10)) for axis in range(1, 5)}
            motion = NS()
            values = dict(nState=15, xAllInitDone=True, xAxesReady=True, tmMoveInit=NS(Q=False),
                          Axes=axes, aPosition={(axis, 0): 10 for axis in axes}, GVL_motion=motion,
                          aConfig={axis: NS(lrStartTolerance=1) for axis in axes}, ABS=abs, INT_TO_UINT=int)
            setattr(axes[1].NcToPlc, position, 11)
            check.run(values)
            self.assertEqual(values['nState'], 20)
            values['nState'] = 15
            for axis in (2, 4):
                setattr(axes[axis].NcToPlc, position, 12)
            check.run(values)
            self.assertEqual((values['nState'], motion.nFaultAxis, motion.udiErrorId), (50, 2, 1004))

    def test_all_axes_use_one_point_before_advancing(self):
        source = re.sub(r'//[^\n]*', '', pou_source(PATH))
        run = StBranch(source[source.index('\n30:') + 4:source.index('\n40:')])
        # 各轴用不同位置标记。记录传给差分函数的参数，核对首尾边界及轴号。
        positions = {(axis, point): axis * 100 + point for axis in range(1, 5) for point in range(4)}
        values = dict(nState=30, nSendPoint=0, nCount=4, nHoldCycles=9, MIN=min,
                      GVL_motion=NS(), aPosition=positions, aSet={}, F_TrajectoryPoint=lambda **args: args)
        for point in range(4):
            run.run(values)
            self.assertEqual(values['GVL_motion'].nCurrentPoint, point)
            self.assertEqual(values['nSendPoint'], min(point + 1, 3))
            self.assertEqual(values['nState'], 40 if point == 3 else 30)
            for axis in range(1, 5):
                self.assertEqual(values['aSet'][axis], dict(
                    lrPrevious=positions[axis, max(point - 1, 0)], lrCurrent=positions[axis, point],
                    lrNext=positions[axis, min(point + 1, 3)], xEndpoint=point in (0, 3)))
        self.assertEqual(values['nHoldCycles'], 0)

    def test_exit_waits_for_feedback_and_distinguishes_stop_from_completion(self):
        source = re.sub(r'//[^\n]*', '', pou_source(PATH))
        start = source.index('\n70:') + 4
        wait = StBranch(source[start:source.index('END_CASE', start)])
        for fault, stopped, expected in [(False, False, 0), (False, True, 0), (True, True, 90)]:
            motion = NS(xError=fault, xDone=False, xStopped=False)
            values = dict(nState=70, xNormalStop=stopped, GVL_motion=motion,
                          xAllStopped=True, xAllDisabled=True, xMovesIdle=True)
            for condition in ('xAllStopped', 'xAllDisabled', 'xMovesIdle'):
                values[condition] = False
                wait.run(values)
                self.assertEqual(values['nState'], 70)
                self.assertFalse(motion.xDone or motion.xStopped)
                values[condition] = True
            wait.run(values)
            self.assertEqual(values['nState'], expected)
            self.assertEqual(motion.xDone, not fault and not stopped)
            self.assertEqual(motion.xStopped, not fault and stopped)

    def test_one_phase_dispatch_and_fixed_motion_call_order(self):
        pou = ET.parse(PATH).find('POU')
        main = re.sub(r'//[^\n]*', '', pou.findtext('./Implementation/ST'))
        actions = [node.get('Name') for node in pou.findall('Action')]
        self.assertEqual(len(actions), 8)
        for name in actions: self.assertEqual(main.count(name + '();'), 1)
        self.assertEqual(main.count('CASE nState OF'), 1)
        dispatch = resolve_state_constants(pou, main)
        self.assertIn('0, 5: A04_ReceiveAndAssemble();', dispatch)
        self.assertIn('10, 15, 20, 30: A05_PrepareAndRun();', dispatch)
        self.assertIn('40, 50, 60, 70: A06_StopAndExit();', dispatch)
        self.assertLess(main.index('A03_ResetAndInterlocks();'), main.index('CASE nState OF'))
        self.assertLess(main.index('END_CASE'), main.index('A07_CallMotionBlocks();'))
        self.assertLess(main.index('A07_CallMotionBlocks();'), main.index('A08_PublishFeedback();'))
        expanded = pou_source(PATH)
        for call in ['aMoveInit[i](', 'aStopInit[i](', 'MC_ExtSetPointGenFeed(', 'aEnable[i](', 'aDisable[i](']:
            self.assertEqual(expanded.count(call), 1, call)
        self.assertRegex(expanded, r'Velocity := 0\.0,\s+Acceleration := 2000\.0,\s+Direction := 1\);')

    def test_invalid_action_graph_and_dispatch_are_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / 'Invalid.TcPOU'
            for entry, body in [('A01_Test();', 'A01_Test();'), ('A02_Missing();', ''),
                                ('CASE nState OF\n0, 5: A01_Test();\nEND_CASE', 'CASE nState OF\n0: x := 1;\nEND_CASE')]:
                root = ET.Element('TcPlcObject')
                pou = ET.SubElement(root, 'POU')
                ET.SubElement(ET.SubElement(pou, 'Implementation'), 'ST').text = entry
                action = ET.SubElement(pou, 'Action', Name='A01_Test')
                ET.SubElement(ET.SubElement(action, 'Implementation'), 'ST').text = body
                ET.ElementTree(root).write(path, encoding='utf-8')
                with self.assertRaises(ValueError): pou_source(path)


if __name__ == '__main__': unittest.main(verbosity=2)
