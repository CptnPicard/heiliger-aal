var cam = UnityEngine.Camera.main;
var cd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
var vol = UnityEngine.Object.FindFirstObjectByType<UnityEngine.Rendering.Volume>();
var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
int defaults = 0;
foreach (var r in UnityEngine.Object.FindObjectsByType<UnityEngine.Renderer>(UnityEngine.FindObjectsSortMode.None))
    if (r.sharedMaterial == null || r.sharedMaterial.name.StartsWith("Default-Material") || r.sharedMaterial.name.StartsWith("Lit")) defaults++;
var comps = vol != null && vol.sharedProfile != null ? string.Join(",", System.Linq.Enumerable.Select(vol.sharedProfile.components, c => c.GetType().Name + (c.active ? "" : "(off)"))) : "none";
bool tmp = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/TextMesh Pro/Resources/TMP Settings.asset") != null;
return $"post={cd.renderPostProcessing} volume={(vol != null && vol.isGlobal)} profile=[{comps}] quality={UnityEngine.QualitySettings.names[UnityEngine.QualitySettings.GetQualityLevel()]} rp={(rp ? rp.name : "null")} hdr={((UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)rp).supportsHDR} defaultMats={defaults} skybox={UnityEngine.RenderSettings.skybox?.name} tmp={tmp}";
