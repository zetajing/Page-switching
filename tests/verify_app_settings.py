"""在临时程序目录验证 JSON 配置加载和页面分批保存。"""
from pathlib import Path
import subprocess
import tempfile
import unittest
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[1]


class AppSettingsChecks(unittest.TestCase):
    def test_initialize_and_save(self):
        with tempfile.TemporaryDirectory(prefix="SwitchAppSettings_") as directory:
            folder = Path(directory)
            sources = ("Infrastructure/AppSettings.cs", "Infrastructure/ProgramDataPaths.cs",
                       "Infrastructure/ControlStationIdentity.cs", "Axis/AxisServiceOptions.cs")
            links = "".join(f'<Compile Include="{escape(str(ROOT / source))}" />' for source in sources)
            config = escape(str(ROOT / "appsettings.json"))
            (folder / "Probe.csproj").write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>'
                '<ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
                '<TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup>'
                f'<ItemGroup>{links}<None Include="{config}" Link="appsettings.json" '
                'CopyToOutputDirectory="PreserveNewest" /></ItemGroup></Project>',
                encoding="utf-8",
            )
            (folder / "Program.cs").write_text(
                (ROOT / "tests/app_settings_checks.cs.txt").read_text(encoding="utf-8"), encoding="utf-8",
            )
            result = subprocess.run(
                ["dotnet", "run", "--project", str(folder / "Probe.csproj"), "-c", "Release", "-v", "quiet"],
                capture_output=True, text=True, encoding="utf-8", timeout=90,
            )
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            print(result.stdout.strip())


if __name__ == "__main__":
    unittest.main(verbosity=2)
