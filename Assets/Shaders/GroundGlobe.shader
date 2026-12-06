Shader "Osiris/GroundGlobe"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "GroundGlobe"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _GLOBE_SURFACE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Centers[16];
            float4 _Regions[16];
            float4 _OwnerColors[16];
            float _RegionCount;
            float _Selected;
            float _Border;
            float4 _FrontLine;
            float4 _Accent;
            float4 _PlanetSunDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.positionOS = input.positionOS.xyz;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                return output;
            }

            float Corner(int3 c)
            {
                int h = c.x * 374761393 + c.y * 668265263 + c.z * 1274126177;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 32767.5 - 1.0;
            }

            float Noise(float3 p)
            {
                int3 i = int3(floor(p));
                float3 f = p - floor(p);
                float3 u = f * f * (3.0 - 2.0 * f);
                float x00 = lerp(Corner(i + int3(0, 0, 0)), Corner(i + int3(1, 0, 0)), u.x);
                float x10 = lerp(Corner(i + int3(0, 1, 0)), Corner(i + int3(1, 1, 0)), u.x);
                float x01 = lerp(Corner(i + int3(0, 0, 1)), Corner(i + int3(1, 0, 1)), u.x);
                float x11 = lerp(Corner(i + int3(0, 1, 1)), Corner(i + int3(1, 1, 1)), u.x);
                return lerp(lerp(x00, x10, u.y), lerp(x01, x11, u.y), u.z);
            }

            float Fbm(float3 p, int octaves)
            {
                float sum = 0.0;
                float amplitude = 0.5;
                for (int o = 0; o < octaves; o++)
                {
                    sum += amplitude * Noise(p);
                    p = p * 2.03 + float3(1.7, 9.2, 3.4);
                    amplitude *= 0.5;
                }
                return sum * 1.6;
            }

            float4 Frag(Varyings input) : SV_Target
            {
            #if defined(_GLOBE_SURFACE)
                float3 v = normalize(input.positionOS);

                float warp = Fbm(v * 3.1 + float3(7.3, 1.1, 4.2), 3) * 0.32;
                int count = (int)_RegionCount;
                int first = 0;
                int second = 0;
                float best = 1e6;
                float runner = 1e6;
                for (int r = 0; r < 16; r++)
                {
                    if (r >= count) break;
                    float d = acos(clamp(dot(v, _Centers[r].xyz), -1.0, 1.0)) + warp * sin(r * 2.39 + 0.7);
                    if (d < best) { runner = best; second = first; best = d; first = r; }
                    else if (d < runner) { runner = d; second = r; }
                }
                float gap = count > 1 ? runner - best : 10.0;

                bool chosen = first == (int)_Selected || second == (int)_Selected;
                float width = fwidth(gap);
                float edge = 1.0 - smoothstep(_Border - width, _Border + width, gap);
                float3 color = _Accent.rgb;
                float alpha = chosen ? edge * 0.9 : 0.0;

                float3 normalWS = normalize(TransformObjectToWorldNormal(v));
                float3 light = _PlanetSunDirection.xyz;
                light = dot(light, light) > 0.001 ? normalize(light) : normalize(float3(-0.6, 0.6, 0.35));
                float lit = 0.45 + 0.55 * saturate(dot(normalWS, light) * 1.5 + 0.3);
                return float4(color * lit, saturate(alpha));
            #else
                return float4(input.color.rgb, 1.0);
            #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
