using UnityEngine;

namespace KoiAI.Utilities
{
    public static class LoadingScreenNavigation
    {
        private static SceneReference _nextSceneOverride;
        private static bool _skipStartCutScene;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _nextSceneOverride = null;
            _skipStartCutScene = false;
        }

        public static void SetNextScene(SceneReference sceneReference, bool skipStartCutScene = false)
        {
            _nextSceneOverride = sceneReference;
            _skipStartCutScene = skipStartCutScene;
        }

        public static void Clear()
        {
            _nextSceneOverride = null;
            _skipStartCutScene = false;
        }

        public static bool PeekSkipStartCutScene()
        {
            return _skipStartCutScene;
        }

        public static void SetSkipStartCutScene(bool skipStartCutScene)
        {
            _skipStartCutScene = skipStartCutScene;
        }

        public static SceneReference ConsumeNextScene()
        {
            SceneReference nextScene = _nextSceneOverride;
            _nextSceneOverride = null;
            return nextScene;
        }

        public static bool ConsumeSkipStartCutScene()
        {
            bool skip = _skipStartCutScene;
            _skipStartCutScene = false;
            return skip;
        }
    }
}
