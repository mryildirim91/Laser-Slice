// Editor bake only. The mesh arrives already turned and scaled, and is drawn with an identity matrix.
Shader "Hidden/LaserSlice/ArtworkCapture"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        CGINCLUDE
        #include "UnityCG.cginc"

        sampler2D _BaseMap;
        float4 _BaseColor;

        struct Varyings
        {
            float4 position : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 normal : TEXCOORD1;
        };

        Varyings Vertex(appdata_base input)
        {
            Varyings output;
            output.position = UnityObjectToClipPos(input.vertex);
            output.uv = input.texcoord.xy;
            output.normal = input.normal;
            return output;
        }
        ENDCG

        // 0: the toy's atlas colour with no lighting.
        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            float4 Fragment(Varyings input) : SV_Target
            {
                return float4(tex2D(_BaseMap, input.uv).rgb * _BaseColor.rgb, 1);
            }
            ENDCG
        }

        // 1: the normal in the tangent space of a piece's front face: +X, +Y and towards the camera.
        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment

            float4 Fragment(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normal);
                return float4(float3(normal.x, normal.y, -normal.z) * 0.5 + 0.5, 1);
            }
            ENDCG
        }
    }
}
