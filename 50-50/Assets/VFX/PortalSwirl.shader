// The swirl that fills a portal goal's mouth. Unlit and see-through, drawn from both sides.
// GoalPortal sets the colour, glow, spin, aspect and flare per goal through a property block.
Shader "FiftyFifty/Portal Swirl"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.55, 1, 1)
        _CoreColor ("Core colour", Color) = (0.03, 0.02, 0.07, 1)
        _Glow ("Glow", Float) = 2.2
        _Opacity ("Opacity", Range(0, 1)) = 0.9
        _Aspect ("Width / height", Float) = 2.25
        _Arms ("Spiral arms", Float) = 4
        _Twist ("Twist", Float) = 5
        _Speed ("Spin speed", Float) = 1.5
        _Rim ("Rim width", Range(0.01, 0.5)) = 0.1
        _Flare ("Flare", Range(0, 1)) = 0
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
            fixed4 _CoreColor;
            float _Glow;
            float _Opacity;
            float _Aspect;
            float _Arms;
            float _Twist;
            float _Speed;
            float _Rim;
            float _Flare;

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
                float2 p = i.uv * 2.0 - 1.0;             // -1..1 across the mouth
                float2 q = float2(p.x * _Aspect, p.y);   // round units: the height is 2
                float r = length(q);
                float a = atan2(q.y, q.x);
                float t = _Time.y * _Speed * (1.0 + _Flare * 2.0);

                // Two spirals turning against each other.
                float spiral = pow(0.5 + 0.5 * sin(a * _Arms + r * _Twist - t), 3.0);
                float counter = 0.5 + 0.5 * sin(a * (_Arms + 1.0) - r * _Twist * 0.6 + t * 0.7);
                float pattern = saturate(spiral * 0.85 + counter * 0.25);

                // Dark in the very middle, so it reads as a hole.
                float core = smoothstep(0.0, 0.7, r);

                // Distance to the nearest edge of the mouth, in round units.
                float2 d = 1.0 - abs(p);
                float edge = min(d.x * _Aspect, d.y);
                float rim = 1.0 - smoothstep(0.0, _Rim, edge);
                float mask = smoothstep(0.0, 0.03, edge);

                float glow = _Glow * (1.0 + _Flare * 2.5);
                float lit = saturate(pattern * core + rim + _Flare * 0.4);
                float3 col = lerp(_CoreColor.rgb, _Color.rgb * glow, lit);

                return fixed4(col, mask * saturate(_Opacity + _Flare * 0.3));
            }
            ENDCG
        }
    }
}
