// PORT: new file (not in the original). MIT license, same as the rest of the port.

using System.Runtime.CompilerServices;

using Microsoft.Xna.Framework.Graphics;

namespace Boku.Fx
{
    /// <summary>
    /// PORT (performance): the EffectParameter objects that ShaderGlobals, LightRig and Luz set on every
    /// registered effect every frame, looked up by name once per effect instead of on every set.
    /// The original did ~40 <c>effect.Parameters["Name"]</c> string lookups per effect per frame (plus
    /// "LightDirection" + i string concatenations); measured 0.055-0.073 -> 0.022-0.025 ms of CPU per frame.
    /// The lookups return exactly what <c>effect.Parameters[name]</c> returns (null for a missing name),
    /// so call sites keep their null checks and behave the same.
    /// </summary>
    public sealed class GlobalEffectParams
    {
        static readonly ConditionalWeakTable<Effect, GlobalEffectParams> table = new ConditionalWeakTable<Effect, GlobalEffectParams>();
        static readonly ConditionalWeakTable<Effect, GlobalEffectParams>.CreateValueCallback create = e => new GlobalEffectParams(e);

        public static GlobalEffectParams For(Effect effect)
        {
            return table.GetValue(effect, create);
        }

        /// <summary>LightRig light count; LightRig caches 4 lights (lightColors/lightDir).</summary>
        public const int kRigLights = 4;

        readonly Effect effect;

        // ShaderGlobals.SetValues (Globals.fx and friends)
        public readonly EffectParameter UILightDirection0, UILightColor0, UILightDirection1, UILightColor1, UILightDirection2, UILightColor2;
        public readonly EffectParameter FogColor, FogVector;
        public readonly EffectParameter EyeLocation, CameraDir, CameraUp, WorldToCamera;
        public readonly EffectParameter BloomColor, BloomStrength;
        public readonly EffectParameter DOF_NearPlane, DOF_FocalPlane, DOF_FarPlane, DOF_MaxBlur;
        public readonly EffectParameter Shininess, ShadowAttenuation, EnvironmentMap;

        // LightRig
        readonly EffectParameter[] lightDirection = new EffectParameter[kRigLights];
        readonly EffectParameter[] lightColorN = new EffectParameter[kRigLights];
        public readonly EffectParameter LightWrap;

        // Luz (point lights)
        public readonly EffectParameter LightPosition, LightColor;

        GlobalEffectParams(Effect effect)
        {
            this.effect = effect;
            EffectParameterCollection p = effect.Parameters;

            UILightDirection0 = p["UILightDirection0"];
            UILightColor0 = p["UILightColor0"];
            UILightDirection1 = p["UILightDirection1"];
            UILightColor1 = p["UILightColor1"];
            UILightDirection2 = p["UILightDirection2"];
            UILightColor2 = p["UILightColor2"];
            FogColor = p["FogColor"];
            FogVector = p["FogVector"];
            EyeLocation = p["EyeLocation"];
            CameraDir = p["CameraDir"];
            CameraUp = p["CameraUp"];
            WorldToCamera = p["WorldToCamera"];
            BloomColor = p["BloomColor"];
            BloomStrength = p["BloomStrength"];
            DOF_NearPlane = p["DOF_NearPlane"];
            DOF_FocalPlane = p["DOF_FocalPlane"];
            DOF_FarPlane = p["DOF_FarPlane"];
            DOF_MaxBlur = p["DOF_MaxBlur"];
            Shininess = p["Shininess"];
            ShadowAttenuation = p["ShadowAttenuation"];
            EnvironmentMap = p["EnvironmentMap"];

            for (int i = 0; i < kRigLights; i++)
            {
                lightDirection[i] = p["LightDirection" + i.ToString()];
                lightColorN[i] = p["LightColor" + i.ToString()];
            }
            LightWrap = p["LightWrap"];

            LightPosition = p["LightPosition"];
            LightColor = p["LightColor"];
        }

        /// <summary>Same as effect.Parameters["LightDirection" + i].</summary>
        public EffectParameter LightDirectionN(int i)
        {
            return i < kRigLights ? lightDirection[i] : effect.Parameters["LightDirection" + i.ToString()];
        }

        /// <summary>Same as effect.Parameters["LightColor" + i].</summary>
        public EffectParameter LightColorN(int i)
        {
            return i < kRigLights ? lightColorN[i] : effect.Parameters["LightColor" + i.ToString()];
        }
    }
}
