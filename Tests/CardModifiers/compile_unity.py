"""Compile runtime scripts against installed Unity/reference assemblies without launching the Editor."""
from pathlib import Path
import xml.etree.ElementTree as ET
import subprocess, tempfile, sys
root=Path(__file__).resolve().parents[2]
project=ET.parse(root/'Assembly-CSharp.csproj').getroot()
ns={'m':'http://schemas.microsoft.com/developer/msbuild/2003'}
refs=[e.text for e in project.findall('.//m:HintPath',ns) if Path(e.text).is_file()]
sources={root/e.attrib['Include'] for e in project.findall('.//m:Compile',ns) if (root/e.attrib['Include']).is_file()}
sources.update((root/'Assets/Scripts').rglob('*.cs'))
sources.update((root/'Assets').glob('**/DottedArrow*/**/*.cs'))
sources.update((root/'Assets').glob('**/DOTweenModuleUI.cs'))
sources = {p for p in sources if 'Editor' not in p.parts}
if '--include-editor' in sys.argv:
    sources.update((root/'Assets/Editor').rglob('*.cs'))
with tempfile.TemporaryDirectory(prefix='card-unity-compile-') as tmp:
    response=Path(tmp)/'compile.rsp'
    response.write_text('\n'.join(['-nostdlib+','-target:library','-langversion:9.0','-define:UNITY_EDITOR;UNITY_EDITOR_OSX;UNITY_6000_2_OR_NEWER;ENABLE_INPUT_SYSTEM;DOTWEEN;UNITY_5_3_OR_NEWER;UNITY_4_6;UNITY_2018_1_OR_NEWER;UNITY_2020_1_OR_NEWER','-nowarn:0649,0169',f'-out:{tmp}/Cards.dll',*[f'-r:"{r}"' for r in refs],*[f'"{p}"' for p in sorted(sources)]]))
    sdk_line = subprocess.check_output(['dotnet', '--list-sdks'], text=True).strip().splitlines()[-1]
    sdk_version, sdk_parent = sdk_line.split(' [', 1)
    sdk = Path(sdk_parent.rstrip(']')) / sdk_version / 'Roslyn/bincore/csc.dll'
    raise SystemExit(subprocess.run(['dotnet',str(sdk),'@'+str(response)],cwd=root).returncode)
