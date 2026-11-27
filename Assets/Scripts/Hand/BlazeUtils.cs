// Gekürzt übernommen aus Unity-Technologies/inference-engine-samples (BlazeDetectionSample/Hand).
using System.Globalization;
using Unity.InferenceEngine;
using Unity.Mathematics;
using UnityEngine;

namespace FunArKiller.Hand
{
    public static class BlazeUtils
    {
        public static float2x3 mul(float2x3 a, float2x3 b)
        {
            return new float2x3(
                a[0][0] * b[0][0] + a[1][0] * b[0][1],
                a[0][0] * b[1][0] + a[1][0] * b[1][1],
                a[0][0] * b[2][0] + a[1][0] * b[2][1] + a[2][0],
                a[0][1] * b[0][0] + a[1][1] * b[0][1],
                a[0][1] * b[1][0] + a[1][1] * b[1][1],
                a[0][1] * b[2][0] + a[1][1] * b[2][1] + a[2][1]
            );
        }

        public static float2 mul(float2x3 a, float2 b)
        {
            return new float2(
                a[0][0] * b.x + a[1][0] * b.y + a[2][0],
                a[0][1] * b.x + a[1][1] * b.y + a[2][1]
            );
        }

        public static float2x3 RotationMatrix(float theta)
        {
            var sin = math.sin(theta);
            var cos = math.cos(theta);
            return new float2x3(cos, -sin, 0, sin, cos, 0);
        }

        public static float2x3 TranslationMatrix(float2 delta) => new float2x3(1, 0, delta.x, 0, 1, delta.y);

        public static float2x3 ScaleMatrix(float2 scale) => new float2x3(scale.x, 0, 0, 0, scale.y, 0);

        /// <summary>Hängt Sigmoid + ArgMax an das Modell, damit nur die beste Detektion zurückgelesen wird.</summary>
        public static (FunctionalTensor, FunctionalTensor, FunctionalTensor) ArgMaxFiltering(FunctionalTensor rawBoxes, FunctionalTensor rawScores)
        {
            var detectionScores = Functional.Sigmoid(Functional.Clamp(rawScores, -100f, 100f));
            var bestScoreIndex = Functional.ArgMax(rawScores, 1).Squeeze();
            var selectedBoxes = Functional.IndexSelect(rawBoxes, 1, bestScoreIndex).Unsqueeze(0);
            var selectedScores = Functional.IndexSelect(detectionScores, 1, bestScoreIndex).Unsqueeze(0);
            return (bestScoreIndex, selectedScores, selectedBoxes);
        }

        static ComputeShader s_Shader;
        static int s_Kernel;
        static readonly int s_Optr = Shader.PropertyToID("Optr");
        static readonly int s_XTex = Shader.PropertyToID("X_tex2D");
        static readonly int s_OHeight = Shader.PropertyToID("O_height");
        static readonly int s_OWidth = Shader.PropertyToID("O_width");
        static readonly int s_OChannels = Shader.PropertyToID("O_channels");
        static readonly int s_XHeight = Shader.PropertyToID("X_height");
        static readonly int s_XWidth = Shader.PropertyToID("X_width");
        static readonly int s_Affine = Shader.PropertyToID("affineMatrix");

        /// <summary>Sampelt srcTexture per Affin-Transformation (Tensor-Pixel → Bild-Pixel) in dstTensor (NHWC).</summary>
        public static void SampleImageAffine(Texture srcTexture, Tensor<float> dstTensor, float2x3 M)
        {
            if (s_Shader == null)
            {
                s_Shader = Resources.Load<ComputeShader>("ComputeShaders/ImageTransform");
                s_Kernel = s_Shader.FindKernel("ImageSample");
            }

            var tensorData = ComputeTensorData.Pin(dstTensor, false);
            s_Shader.SetTexture(s_Kernel, s_XTex, srcTexture);
            s_Shader.SetBuffer(s_Kernel, s_Optr, tensorData.buffer);
            s_Shader.SetInt(s_OHeight, dstTensor.shape[1]);
            s_Shader.SetInt(s_OWidth, dstTensor.shape[2]);
            s_Shader.SetInt(s_OChannels, dstTensor.shape[3]);
            s_Shader.SetInt(s_XHeight, srcTexture.height);
            s_Shader.SetInt(s_XWidth, srcTexture.width);
            s_Shader.SetMatrix(s_Affine, new Matrix4x4(
                new Vector4(M[0][0], M[0][1]), new Vector4(M[1][0], M[1][1]),
                new Vector4(M[2][0], M[2][1]), Vector4.zero));
            s_Shader.Dispatch(s_Kernel, (dstTensor.shape[1] + 7) / 8, (dstTensor.shape[2] + 7) / 8, 1);
        }

        public static float[,] LoadAnchors(string csv, int numAnchors)
        {
            var anchors = new float[numAnchors, 4];
            var lines = csv.Split('\n');
            for (var i = 0; i < numAnchors; i++)
            {
                var values = lines[i].Split(',');
                for (var j = 0; j < 4; j++)
                    anchors[i, j] = float.Parse(values[j], CultureInfo.InvariantCulture);
            }
            return anchors;
        }
    }
}
