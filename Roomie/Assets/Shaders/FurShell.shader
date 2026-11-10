// Шерсть «слоями» (shell fur): модель рисуется ещё несколько раз, каждый слой чуть раздут по нормалям,
// и на каждом слое остаются только точки-волоски, которые к кончикам становятся тоньше.
// Волоски раскиданы по поверхности модели в позе покоя (UV2/UV3), а не по развёртке текстуры, поэтому не тянутся полосами.
// Край волоска сглажен через Alpha To Coverage (работает при MSAA, на Quest он включён).
Shader "Roomie/FurShell"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
        _FurMask ("Fur Mask (white = fur)", 2D) = "white" {}
        _Shell ("Shell 0..1", Range(0,1)) = 0.5
        _FurLength ("Fur Length (object units)", Float) = 0.01
        _Density ("Strands per model size", Float) = 380
        _Thickness ("Strand Thickness", Range(0,1)) = 0.9
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Fur"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_FurMask); SAMPLER(sampler_FurMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _Shell, _FurLength, _Density, _Thickness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float3 restPos : TEXCOORD2;
                float3 restNormal : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 restPos : TEXCOORD2;
                float3 restNormal : TEXCOORD3;
                float3 positionWS : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // там, где маска серая (у глаз, носа, на подушечках), шерсть короче
                half mask = SAMPLE_TEXTURE2D_LOD(_FurMask, sampler_FurMask, v.uv, 3).r;
                float3 pos = v.positionOS.xyz + v.normalOS * (_FurLength * _Shell * mask);
                o.positionWS = TransformObjectToWorld(pos);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.restPos = v.restPos;
                o.restNormal = v.restNormal;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            half4 frag (Varyings i) : SV_Target
            {
                half mask = SAMPLE_TEXTURE2D(_FurMask, sampler_FurMask, i.uv).r;
                clip(mask - 0.5);

                // Плоскость, в которой раскладываем волоски, — та, на которую поверхность смотрит прямее всего
                float3 n = abs(i.restNormal);
                float2 p = (n.x > n.y && n.x > n.z) ? i.restPos.yz : ((n.y > n.z) ? i.restPos.xz : i.restPos.xy);
                float2 cell = p * _Density;
                float2 id = floor(cell);
                float h = Hash(id);
                float2 offset = (float2(Hash(id + 3.1), Hash(id + 7.7)) - 0.5) * 0.5;
                float dist = length(frac(cell) - 0.5 - offset) * 2.0;
                float strandLength = 0.6 + 0.4 * h;                         // волоски разной длины
                float radius = _Thickness * saturate(1.0 - _Shell / strandLength);
                float edge = max(fwidth(dist), 0.02);
                float coverage = saturate((radius - dist) / edge + 0.5);    // мягкий край волоска
                clip(coverage - 0.3);

                half4 baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor * (0.96 + 0.08 * h);
                float3 nw = normalize(i.normalWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = saturate(dot(nw, light.direction));
                half3 ambient = SampleSH(nw);
                half ao = lerp(0.88, 1.06, _Shell);                       // у корней чуть темнее, кончики светлее
                half3 color = baseColor.rgb * (ambient + light.color * ndl * light.shadowAttenuation) * ao;
                return half4(color, coverage);
            }
            ENDHLSL
        }
    }
}
