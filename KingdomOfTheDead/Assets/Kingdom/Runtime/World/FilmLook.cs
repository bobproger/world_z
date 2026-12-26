using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Kotd.Core;

namespace Kotd.Game
{
    // Low quality deliberately retains existing lighting without a full-screen pass.
    public sealed class FilmLook : MonoBehaviour
    {
        UniversalAdditionalCameraData _camera;
        Volume _volume;
        VolumeProfile _profile;
        ColorAdjustments _color;
        Bloom _bloom;
        Vignette _vignette;
        Tonemapping _tone;
        public void Init(Camera camera, VolumeProfile preset)
        {
            _camera=camera.GetUniversalAdditionalCameraData();
            _volume=gameObject.AddComponent<Volume>();
            _volume.isGlobal=true; _volume.priority=5;
            if(preset!=null) { _volume.sharedProfile=preset; _profile=_volume.profile; }
            else { _profile=ScriptableObject.CreateInstance<VolumeProfile>(); _volume.profile=_profile; }
            if(!_profile.TryGet(out _color)) _color=_profile.Add<ColorAdjustments>(true);
            _color.contrast.Override(9f); _color.saturation.Override(-4f);
            if(!_profile.TryGet(out _vignette)) _vignette=_profile.Add<Vignette>(true);
            _vignette.intensity.Override(.10f); _vignette.smoothness.Override(.55f);
            if(!_profile.TryGet(out _tone)) _tone=_profile.Add<Tonemapping>(true);
            _tone.mode.Override(TonemappingMode.ACES);
            if(!_profile.TryGet(out _bloom)) _bloom=_profile.Add<Bloom>(true);
            _bloom.intensity.Override(.13f);
            _bloom.threshold.Override(1.15f);
            _bloom.scatter.Override(.50f);
            _bloom.highQualityFiltering.Override(false);
        }
        public void ApplyQuality(LodProfile p)
        {
            bool low=p==LodProfile.Low, high=p.Level>=2;
            _volume.enabled=!low; _camera.renderPostProcessing=!low;
            _tone.active=high; _bloom.active=high;
            // На «Максимуме» свечение мягче и шире, но не сильнее: пересвета быть не должно.
            _bloom.highQualityFiltering.Override(p.Level>2); _bloom.scatter.Override(p.Level>2?.58f:.50f);
            _camera.GetComponent<Camera>().allowHDR=high;
        }
        public void Daylight(float light)
        {
            _color.saturation.value=Mathf.Lerp(-7f,-4f,light);
            _color.postExposure.value=Mathf.Lerp(.09f,-.03f,light);
            _vignette.intensity.value=Mathf.Lerp(.15f,.09f,light);
        }
        void OnDestroy()
        {
            if(_profile!=null) Destroy(_profile);
        }
    }
}
