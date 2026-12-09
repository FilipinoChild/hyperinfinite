Shader "HyperInfinite/Sprite Flash"
{
    // Draws a sprite as a flat silhouette in one color, keeping its black outline: the white flash an
    // enemy gives when it's hit. FaceCamera swaps a sprite onto this for a few hundredths of a second.
    Properties
    {
        _MainTex ("Sprite", 2D) = "white" {}
        _FlashColor ("Flash Color", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _FlashColor;
            half _Cutoff;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float4 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(position);
                output.uv = uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 pixel = tex2D(_MainTex, input.uv);
                clip(pixel.a - _Cutoff);
                // The outline (anything close to black) stays as drawn; everything else takes the flash color
                half dark = step(pixel.r + pixel.g + pixel.b, 0.12);
                half3 color = lerp(_FlashColor.rgb, pixel.rgb, dark);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
