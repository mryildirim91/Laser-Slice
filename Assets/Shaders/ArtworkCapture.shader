// Editor bake only: the toy's atlas colour with no lighting.
Shader "Hidden/LaserSlice/ArtworkCapture"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            sampler2D _BaseMap;
            float4 _BaseColor;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vertex(appdata_base input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.texcoord.xy;
                return output;
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                return float4(tex2D(_BaseMap, input.uv).rgb * _BaseColor.rgb, 1);
            }
            ENDCG
        }
    }
}
