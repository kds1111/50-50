// The Wall Dash wall: one flat colour, see-through, drawn from both sides, no lighting, so it
// matches the HUD colour it is given. WallDashTrail sets the colour and opacity per wall
// through a property block.
Shader "FiftyFifty/Wall Dash"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.55, 1, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.4
        _EdgeGlow ("Top and bottom edge brightness", Range(0, 1)) = 0.35
        _EdgeWidth ("Edge width (share of height)", Range(0, 0.5)) = 0.06
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Opacity;
            float _EdgeGlow;
            float _EdgeWidth;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // uv.y runs 0 at the floor to 1 at the top: a slightly brighter, more solid band
                // along both edges gives the wall a readable outline without changing its colour.
                float fromEdge = min(i.uv.y, 1.0 - i.uv.y);
                float edge = 1.0 - smoothstep(0.0, max(_EdgeWidth, 0.0001), fromEdge);
                fixed3 colour = lerp(_Color.rgb, 1.0, edge * _EdgeGlow * 0.5);
                float alpha = saturate(_Opacity + (edge * _EdgeGlow * (1.0 - _Opacity)));
                return fixed4(colour, alpha);
            }
            ENDCG
        }
    }
}
