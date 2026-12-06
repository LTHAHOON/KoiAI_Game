namespace KoiAI.Utilities
{
    public static class LoadingScreenNavigation
    {
        private static SceneReference _nextSceneOverride;

        public static void SetNextScene(SceneReference sceneReference)
        {
            _nextSceneOverride = sceneReference;
        }

        public static SceneReference ConsumeNextScene()
        {
            SceneReference nextScene = _nextSceneOverride;
            _nextSceneOverride = null;
            return nextScene;
        }
    }
}
