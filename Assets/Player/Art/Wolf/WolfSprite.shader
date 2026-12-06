Shader "Ashen Paw/Wolf Sprite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [PerRendererData] _FlashColor ("Flash Tint", Color) = (1,1,1,0)
        [PerRendererData] _AshDissolve ("Ash Dissolve", Range(0,1)) = 0
        [PerRendererData] _AshInfusion ("Ash Infusion", Vector) = (0,0,0,0)
        _WhiteCutoff ("White Background Cutoff", Range(0,1)) = 0.3
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "CanUseSpriteAtlas"="True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _FlashColor;
            half _WhiteCutoff;
            float _AshDissolve;
            float4 _AshInfusion;
            float4 _MainTex_TexelSize;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; float localX : TEXCOORD1; fixed4 color : COLOR; };
            v2f vert(appdata input)
            {
                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                output.localX = input.vertex.x;
                output.color = input.color * _Color;
                return output;
            }
            fixed4 frag(v2f input) : SV_Target
            {
                fixed4 pixel = tex2D(_MainTex, input.uv);
                half low = min(pixel.r, min(pixel.g, pixel.b));
                half high = max(pixel.r, max(pixel.g, pixel.b));
                clip(max(_WhiteCutoff - low, high - low - 0.12));
                fixed4 color = pixel * input.color;
                if (_AshInfusion.z > 0 && _AshInfusion.x > 0 && pixel.a > 0)
                {
                    half corruption = _AshInfusion.x;
                    half eye = smoothstep(0.10, 0.28, min(pixel.r, pixel.g) - pixel.b);
                    half3 darkFur = color.rgb * half3(0.19, 0.15, 0.24);
                    color.rgb = lerp(color.rgb, darkFur, corruption);
                    color.rgb = lerp(color.rgb, half3(0.84, 0.40, 1.0), eye * corruption);
                }
                else if (_AshInfusion.x > 0 && pixel.a > 0)
                {
                    half fur = smoothstep(0.13, 0.64, high);
                    half sweepPosition = lerp(-0.84, 0.82, saturate(_AshInfusion.y * 1.5));
                    half wave = 1.0 - smoothstep(0.10, 0.57, abs(input.localX - sweepPosition));
                    half heat = _AshInfusion.x * (0.43 + wave * 0.48);
                    half3 ember = lerp(half3(0.42, 0.13, 0.13), half3(1.0, 0.61, 0.30), fur);
                    color.rgb = lerp(color.rgb, ember, saturate(heat * fur));
                    color.rgb += half3(0.29, 0.12, 0.035) * (wave * _AshInfusion.x * fur * fur);
                }
                color.rgb = lerp(color.rgb, _FlashColor.rgb, _FlashColor.a);
                if (_AshDissolve > 0)
                {
                    float2 cell = floor(input.uv * _MainTex_TexelSize.zw / 2.0);
                    float grain = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
                    float edge = grain - _AshDissolve;
                    clip(edge);
                    color.rgb = lerp(color.rgb, float3(0.32, 0.28, 0.27), saturate(1.0 - edge * 6.0));
                }
                return color;
            }
            ENDCG
        }
    }
}
