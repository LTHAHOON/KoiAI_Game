# Koi AI Workspace Instructions

- Work primarily under `Assets/_KoiAI_Project/Assets`.
- Do not modify `Assets/PracticeProject` or `Assets/_Recovery` unless explicitly requested.
- Keep the Unity 6000.4.0f1, URP, Unity Input System, UniTask, R3, and Cinemachine architecture intact.
- Use the `KoiAI` namespace grouped by feature (for example `KoiAI.UI`, `KoiAI.Input`, `KoiAI.Quest`, `KoiAI.AI`).
- Private fields use `_camelCase`; Inspector fields use `[SerializeField]`.
- Public types, methods, properties, and events use PascalCase.
- Event handlers use `On...` names. Event and R3 subscriptions must be disposed or bound with `AddTo(this)`.
- Prefer existing Singleton, PoolManager, PopUpManager, AsyncSceneChanger, and UI MVP patterns instead of adding parallel systems.
- Preserve serialized field names, type names, scene/prefab/UXML references, and existing misspelled compatibility APIs.
- Do not directly bulk-edit `.unity`, `.prefab`, `.asset`, or `.meta` files. Use Unity Editor or Unity MCP for scene and asset changes.
- Use Inspector references rather than runtime searches. Check serialized references and log meaningful initialization failures.
- Use UniTask for async work and R3 for repeated observations when existing project patterns support it.
- For UI popups, use `PopUpManager.ChangePopUpState`; do not directly toggle popup GameObjects.
- Validate changes with the smallest relevant Unity build/test or EditMode test and preserve existing behavior.
- Follow the detailed repository conventions in `AGENTS.md`.
