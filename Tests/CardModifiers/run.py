"""Run the production domain code with engine/scene boundaries replaced; no test packages."""
from pathlib import Path
import subprocess, tempfile
root = Path(__file__).resolve().parents[2]
with tempfile.TemporaryDirectory(prefix='card-modifier-tests-') as temp:
    work = Path(temp)
    patterns = [
        'Data/Card/CardDataBase.cs', 'Gameplay/Card/CardSpriteLoader.cs', 'Data/Buff/*.cs', 'Data/Card/CardManagerConfig.cs', 'Gameplay/Enemy/EnemyAI/EnemyController.cs', 'Managers/CardManager.cs', 'Managers/RunManager.cs', 'Gameplay/Player/PlayerController.cs', 'Gameplay/Card/Zones/DeckManager.cs', 'Data/Card/CardDataSo.cs', 'Data/Card/TargetSpec.cs',
        'Data/Effect/AddBuffPayload.cs', 'Gameplay/Battle/ActionQueue/Actions/AddBuffAction.cs', 'Data/Effect/MoveCorePayload.cs', 'Data/Effect/NodeAreaPayload.cs', 'Data/Effect/IEffect.cs', 'Data/Effect/EffectPayload.cs', 'Data/Effect/EffectSourceContext.cs', 'Data/Effect/AddModifierPayload.cs',
        'Gameplay/Target/ITargetSource.cs', 'Gameplay/Target/ITargetExpander.cs', 'Gameplay/Target/AreaShape.cs', 'Gameplay/Target/AreaExpander.cs', 'Gameplay/Card/Runtime/CardTargetSource.cs', 'Gameplay/Card/Runtime/CardPlayAssembler.cs', 'Gameplay/Card/Runtime/CardPlayer.cs', 'Gameplay/Card/ActionSteps/IActionStep.cs', 'Gameplay/Card/Modifiers/*.cs', 'Gameplay/Card/CardModel.cs', 'Gameplay/Card/SelectionMode.cs',
        'Gameplay/Card/Cost/CostData.cs', 'Gameplay/Card/Cost/CostSystem.cs', 'Gameplay/Card/Cost/ResolvedCost.cs',
        'Gameplay/Card/Cost/PaymentSession.cs', 'Gameplay/Card/ActionSteps/ActionContext.cs', 'Gameplay/Card/Zones/CardZone.cs',
        'Gameplay/Battle/Buff/*.cs', 'Gameplay/Battle/ActionQueue/ActionQueue.cs',
        'Gameplay/Battle/ActionQueue/GameContext.cs', 'Gameplay/Battle/ActionQueue/GameAction.cs',
        'Gameplay/Battle/ActionQueue/GameActionResult.cs', 'Gameplay/Battle/ActionQueue/Actions/AddModifierAction.cs',
        'Utils/EventBus/EventBus.cs', 'Utils/EventBus/EventBinding.cs',
        'Gameplay/Battle/EmberManager.cs',
        'Gameplay/Card/CardUIShowPanel/CardUIShowPanelModel.cs',
        'Gameplay/Card/CardUIShowPanel/CardUIShowPanelController.cs',
        'Gameplay/Card/CardUIShowPanel/CardUIView.cs'
    ]
    sources = [*Path(__file__).parent.glob('*.cs')]
    for pattern in patterns:
        sources.extend(p for p in (root / 'Assets/Scripts').glob(pattern) if p.name != 'BuffEventTypeDrawer.cs')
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
