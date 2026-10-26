# Guoba v2 isolated Unity import

The source importer runs only in a private project. It refuses the source project itself. Do not copy `GuobaV2Import.cs` into the live project's Assets to rebuild this delivery.

`prepare_unity_validation.py` constructs a temporary Unity 6000.3.4f1 project using installed local package-cache paths. `GuobaV2Import.Run` copies the exported FBX, stage-6 shader and three painted maps into that private project's `Assets/Project/Art/Summons/GuobaV2`. It builds the Generic avatar, extracts the four clips, creates the pure-data Animator controller, LODGroup, fire timing preview, prefab and review scene, and writes import/geometry/controller/render reports. No package download is needed.

The private startup color space must match `-guobaColorSpace` (`Gamma` for the current source project). The importer verifies `QualitySettings.activeColorSpace` rather than assuming that changing a setting mid-run changes the graphics device. The preparer initially configures Linear; before a Gamma run, set only the private project's `m_ActiveColorSpace` to `0`, then launch a new batch editor. The earlier Linear report is preserved separately.

Typical preparation from the source project root:

```powershell
& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/UnityIntegration/prepare_unity_validation.py' --project 'E:/Program Files/Unity/RogueliteTurnbasedProject' --artifacts 'E:/Program Files/Unity/RogueliteTurnbasedProject/Artifacts/Summons/Guoba-v2/Stage07-08/Unity'
```

Launch the returned private project path with the installed editor in hidden batch mode, using `-executeMethod GuobaV2Import.Run -guobaSourceProject "E:/Program Files/Unity/RogueliteTurnbasedProject" -guobaOutput <artifact-folder> -guobaColorSpace Gamma -logFile <log-path>`. Keep graphics enabled for the URP proof. The method exits the private editor after writing its report. Never point this command at an already-open project.

Read and visually review the final character screenshots. Numerical pass alone is marked `PASS_REQUIRES_VISUAL_REVIEW`. `verify_unity_delivery.py --isolated <private-project> --visual-reviewed` checks the compiled source copy, exported FBX, texture hashes, clip/rig/culling results and GPU diagnostic palette, and records that visual review. `stage_unity_assets.py` then copies only the new non-script art folder and metadata into the source project. It refuses a changed existing delivery and validates serialized GUID references against supplied assets and installed packages.

```powershell
& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/UnityIntegration/verify_unity_delivery.py' --isolated <private-project> --visual-reviewed

& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/UnityIntegration/stage_unity_assets.py' --project 'E:/Program Files/Unity/RogueliteTurnbasedProject' --isolated <private-project> --artifacts 'E:/Program Files/Unity/RogueliteTurnbasedProject/Artifacts/Summons/Guoba-v2/Stage07-08/Unity'
```

The delivered controller has `Summon`, `Attack` and `Despawn` triggers and an Idle default. The prefab retains a 180-degree visual yaw correction; preserve it when assigning gameplay-facing rotations. No battle profile or legacy prefab is replaced. The included fire effect is only a presentation socket/timing proof.

The importer samples each source frame to extend skinned bounds in the chosen stable root space and asserts that evaluated vertices fit those bounds. Character proof images render imported `BakeMesh` samples through URP; actual Animator state evaluation is checked separately. These tests do not certify GPU skinning frame time, another graphics API, a player build's shader stripping, or final gameplay/VFX integration.
