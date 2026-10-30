"""Run the production domain code with engine/scene boundaries replaced; no test packages."""
from pathlib import Path
import subprocess, tempfile
root = Path(__file__).resolve().parents[2]
with tempfile.TemporaryDirectory(prefix='card-modifier-tests-') as temp:
    work = Path(temp)
    sources = [*Path(__file__).parent.glob('*.cs'), root/'Assets/Scripts/Data/Card/CardDataBase.cs', root/'Assets/Scripts/Gameplay/Card/CardSpriteLoader.cs']
    sdk_line = subprocess.check_output(['dotnet', '--list-sdks'], text=True).strip().splitlines()[-1]
    sdk_version, sdk_parent = sdk_line.split(' [', 1)
    sdk_root = Path(sdk_parent.rstrip(']')) / sdk_version
    sdk = sdk_root / 'Roslyn/bincore/csc.dll'
    packs = sdk_root.parent.parent / 'packs/Microsoft.NETCore.App.Ref'
    refs = sorted((sorted(packs.iterdir())[-1] / 'ref/net10.0').glob('*.dll'))
    response = work/'tests.rsp'
    response.write_text('\n'.join(['-target:exe', '-langversion:latest', '-nowarn:0649,0169',
        '-out:'+str(work/'Tests.dll'), *['-r:'+str(p) for p in refs], *[str(p) for p in sources]]))
    compiled = subprocess.run(['dotnet', str(sdk), '@'+str(response)], cwd=root)
    if compiled.returncode: raise SystemExit(compiled.returncode)
    (work/'Tests.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    raise SystemExit(subprocess.run(['dotnet',str(work/'Tests.dll')], cwd=root, timeout=45).returncode)
