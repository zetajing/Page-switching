"""用旧窗体的非吸收参数表达式和当前 DLL 分别调用同一组 WP 程序。"""
import math
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

OLD = Path(sys.argv[1]).resolve()
ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / "bin/Debug/net8.0-windows10.0.19041.0"
WORK = Path(tempfile.mkdtemp(prefix="wp-check-"))
print(WORK, flush=True)
POINTS = int(sys.argv[2]) if len(sys.argv) > 2 else 8192
SPECTRUM = WORK / "input.dat"
# 固定同一份合成谱，比较不同输出长度时只改变点数。
def make_spectrum():
    rows = 16385
    with SPECTRUM.open("w", encoding="ascii") as output:
        for i in range(rows):
            frequency = 25 * i / (rows - 1)
            density = 0.003 * math.exp(-((frequency - 0.5) / 0.12) ** 2)
            output.write(f"{frequency:.10f}\t{density:.12f}\n")


make_spectrum()
FIELDS = [
    {1: "0.8", 2: "2", 3: "0.1", 6: "0.514", 5: "3"},
    {2: "0.8", 3: "2", 4: "0.1", 19: "0.5", 13: "5", 18: "-25", 16: "25",
     7: "3.3", 8: "12345", 6: "0.514", 5: "3"},
    {12: "0.8", 6: "0.6", 10: "0.514", 11: "4", 8: "30"},
]


def get_old_lines(page, output):
    # 从旧源码提取固定前缀和非吸收分支，避免用新代码自己生成预期结果。
    source = (OLD / f"NodePage_4_{page}.cs").read_text(encoding="utf-8-sig")
    block = source.split('string Path = "BasicParameters', 1)[1].split("byte[] dataTXT", 1)[0]
    prefix, branch = block.split("if (MainForm.吸收方式)", 1)
    body = prefix + branch.split("else", 1)[1]
    keys = re.findall(r'("[^"\n]*"|[\w.]+)\s*\+\s*"\\r\\n"', body)
    values = {f"uiTextBox{i}.Text": value for i, value in FIELDS[page - 1].items()}
    values.update({"NP3_Combox_ZhouCtrl.Text": "0.02", "uiComboBox1.Text": str(POINTS),
                   "wavetype": "2", "spectratype": "1", "regulartheory": "1",
                   "irregulartheory": "1", "side": "1", "ph": str(output),
                   "PH": str(output), "PH1": str(SPECTRUM)})
    lines = [key.strip('"') if key.startswith('"') else values[key] for key in keys]
    assert len(lines) == (15 if page == 3 else 22), lines
    return lines


def run_old(page):
    folder = WORK / str(page)
    folder.mkdir()
    program = "WP-7.exe" if page == 3 else "WP-5-6.exe"
    name = "BasicParameters_user.dat" if page == 3 else "BasicParameters.dat"
    output = folder / "output.csv"
    lines = get_old_lines(page, output)
    (folder / name).write_bytes(("\r\n".join(lines) + "\r\n").encode("gbk"))
    result = subprocess.run([WORK / "tools" / program], cwd=folder, timeout=90,
                            capture_output=True)
    if result.returncode:
        print(f"old page {page}: {result.returncode}", result.stderr[:100])
    return lines, result.returncode


# 引用真实上位机 DLL，不启动主窗体、ADS 或 PLC。
PROBE = """
using System.IO;
using System.Reflection;
using Page_switching;
var assembly = typeof(RegularWaveParameters).Assembly;
var service = assembly.GetType("Page_switching.WaveformGeneratorService", true)!;
var token = CancellationToken.None;
async Task Run(string method, params object[] args)
{
    var entry = service.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!;
    try
    {
        await (Task)entry.Invoke(null, args)!;
    }
    catch (Exception error)
    {
        // 保留每一项的错误，避免一个外部程序失败时丢失另外两项的结果。
        File.WriteAllText(method + ".error", error.ToString());
    }
}
var regular = new RegularWaveParameters(0.8, 2, 0.1, 0.02, POINT_COUNT, 0.514, 3, 1, 1);
var irregular = new IrregularWaveParameters(0.8, 2, 0.1, 0.02, POINT_COUNT, 0.514, 3,
    3.3, 12345, 0.5, 5, -25, 25, 2, 1, 1, 1);
await Run("GenerateRegularAsync", regular, "new1.csv", token);
await Run("GenerateIrregularAsync", irregular, "new2.csv", token);
await Run("GenerateCustomSpectrumAsync", 0.8, 0.02, POINT_COUNT, 0.6, 0.514, 4.0, 30, 1,
    Path.GetFullPath("input.dat"), "new3.csv", token);
"""


def run_new():
    project = f"""<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0-windows10.0.19041.0</TargetFramework>
<UseWindowsForms>true</UseWindowsForms><UseWPF>true</UseWPF><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
<ItemGroup><Reference Include="Page switching">
<HintPath>{BUILD / "Page switching.dll"}</HintPath></Reference></ItemGroup></Project>"""
    (WORK / "probe.csproj").write_text(project, encoding="utf8")
    (WORK / "Program.cs").write_text(
        PROBE.replace("POINT_COUNT", str(POINTS)), encoding="utf8")
    subprocess.run(["dotnet", "build", "-v:q", "-p:NuGetAudit=false"], cwd=WORK, check=True)
    target = WORK / "bin/Debug" / BUILD.name
    shutil.copy(ROOT / "appsettings.json", target)
    shutil.copytree(WORK / "tools", target / "WavePrograms")
    (WORK / "new3.csv").write_bytes(b"original CSV")
    subprocess.run(["dotnet", target / "probe.dll"], cwd=WORK, check=True, timeout=200)
    return target / "WavePrograms/runtime"


def compare(page, reference, runtime):
    lines, old_exit = reference
    method = ["Regular", "Irregular", "CustomSpectrum"][page - 1]
    error = WORK / f"Generate{method}Async.error"
    new_file = WORK / f"new{page}.csv"
    old_file = WORK / str(page) / "output.csv"
    paths = 2 if page == 3 else 1
    for dat in runtime.glob("*/BasicParameters*.dat"):
        actual = dat.read_text(encoding="gbk").splitlines()
        if actual[:-paths] == lines[:-paths]:
            if page == 3:
                assert Path(actual[-1]).read_bytes() == SPECTRUM.read_bytes()
            # 仅当旧程序本身也返回 170 时，验证失败提示和原文件保护。
            if page == 3 and POINTS == 131072 and old_exit == 170:
                message = error.read_text(encoding="utf8")
                assert "WP-7.exe 栈溢出（退出码 170）" in message
                assert new_file.read_bytes() == b"original CSV"
                print("WP-7: both exited 170, Chinese message verified, original CSV preserved")
                return True
            if old_exit or error.exists():
                print(f"page {page}: DAT fields match, old exit {old_exit}, "
                      f"new CSV present: {new_file.exists()}")
                if error.exists():
                    print(error.read_text(encoding="utf8").splitlines()[0])
                return False
            result = new_file.read_bytes()
            expected = old_file.read_bytes()
            assert Path(actual[-paths]).read_bytes() == result
            break
    else:
        raise AssertionError(f"DAT mismatch {page}")
    assert len(result.splitlines()) == POINTS + 9
    points = [float(row.split(b",")[0]) for row in result.splitlines()[9:]]
    assert all(map(math.isfinite, points)) and max(points) > min(points)
    assert result == expected, f"CSV mismatch {page}"
    print(f"page {page}: DAT fields match, {POINTS} points, CSV byte identical")
    return True


(WORK / "tools").mkdir()
for exe in ("WP-5-6.exe", "WP-7.exe"):
    shutil.copy(OLD / "bin/Debug" / exe, WORK / "tools")
references = [run_old(page) for page in range(1, 4)]
runtime = run_new()
passed = []
for page, reference in enumerate(references, start=1):
    passed.append(compare(page, reference, runtime))
if not all(passed):
    sys.exit("Some waveforms could not be verified. See the working directory above.")
