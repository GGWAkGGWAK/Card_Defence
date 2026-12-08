using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CardDefense.Editor
{
    public static class WindowsBuild
    {
        [MenuItem("Card Defense/Build Windows Isolated QA")]
        public static void BuildIsolatedQa()
        {
            BuildIsolatedQaTo("Windows-AudioQA-20261003");
        }

        private static void BuildIsolatedQaTo(string folder)
        {
            string originalProduct = PlayerSettings.productName;
            try
            {
                // A separate product isolates both PlayerPrefs and persistentDataPath.
                PlayerSettings.productName = "Card Defense QA";
                Build("CardDefense-QA.exe", BuildOptions.Development,
                    "CARD_DEFENSE_WINDOWS_ISOLATED_QA_SUCCESS", folder);
            }
            finally
            {
                PlayerSettings.productName = originalProduct;
            }
        }

        public static void BuildUiQa()
        {
            BuildIsolatedQa();
        }
        public static void BuildVisualQa()
        {
            BuildIsolatedQa();
        }
        [MenuItem("Card Defense/Build Windows Development")]
        public static void BuildDevelopment()
        {
            Build("CardDefense-Windows-Development.exe", BuildOptions.Development,
                "CARD_DEFENSE_WINDOWS_BUILD_SUCCESS");
        }

        [MenuItem("Card Defense/Build Windows Release")]
        public static void BuildRelease()
        {
            Build("CardDefense-Windows.exe", BuildOptions.None,
                "CARD_DEFENSE_WINDOWS_RELEASE_SUCCESS");
        }

        private static void Build(string fileName, BuildOptions options, string marker, string folder = "Windows")
        {
            string outputDirectory = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../Builds/" + folder));
            Directory.CreateDirectory(outputDirectory);
            string outputPath = Path.Combine(outputDirectory, fileName);

            PlayerSettings.defaultScreenWidth = 540;
            PlayerSettings.bundleVersion = AndroidReleaseBuild.ProductVersion;
            PlayerSettings.defaultScreenHeight = 960;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/CardDefensePrototype.unity" },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = options
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Windows build failed: " + report.summary.result);

            Debug.Log(marker + ": " + outputPath + " / " + report.summary.totalSize + " bytes");
        }
    }
}
