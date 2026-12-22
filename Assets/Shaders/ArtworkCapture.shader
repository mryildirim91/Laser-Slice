// Editor bake only: draws the model's silhouette in white, for tracing its outline. The mesh arrives already
// turned and scaled, and is drawn with an identity matrix.
Shader "Hidden/LaserSlice/ArtworkCapture"
{
    SubShader
    {
        Pass
        {
            Cull Off

            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            float4 Vertex(float4 position : POSITION) : SV_POSITION
            {
                return UnityObjectToClipPos(position);
            }

            float4 Fragment() : SV_Target
            {
                return 1;
            }
            ENDCG
        }
    }
}
