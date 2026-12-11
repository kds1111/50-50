// The item box: one solid colour with simple shading (lit from a fixed direction, so each face of
// the spinning cube reads as a different shade), no texture. ItemBox sets the colour through a
// property block.
Shader "FiftyFifty/Item Box"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.84, 0.1, 1)
        _Shade ("How dark the shaded faces get", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Shade;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float light = saturate(dot(normalize(i.normal), normalize(float3(0.4, 1.0, 0.3))));
                return fixed4(_Color.rgb * lerp(1.0 - _Shade, 1.0, light), 1.0);
            }
            ENDCG
        }
    }
}
