using UnityEngine;
using UnityEngine.Serialization;

namespace Settings
{
	[CreateAssetMenu]
	public class MeshSettings : UpdatableData
	{
		public const int numSupportedLODs = 5;
		private const int numSupportedChunkSizes = 9;
		private const int numSupportedFlatshadedChunkSizes = 3;
		private static readonly int[] chunkVertexSizes = {48, 72, 96, 120, 144, 168, 192, 216, 240};
		private static int numOfExtraVertices => 3;
		
		[HideInInspector]
		public int numOfOutOfMeshVertices = 2;

		[Header("How large a chunk is")]
		[FormerlySerializedAs("meshScale")]
		[Min(1)] public int chunkScale = 1;

		[Tooltip("Base terrain sample spacing in metres. Zero uses the chunk scale.")]
		[Min(0)] public int sampleSpacing;

		// Use a divisor so samples land exactly on both chunk borders.
		public int meshScale => sampleSpacing > 0 && sampleSpacing <= chunkScale && chunkScale % sampleSpacing == 0
			? sampleSpacing
			: chunkScale;
		
		[Header("Chunk footprint preset")]
		[Range(0,numSupportedChunkSizes-1)]
		public int vertexSizeIndex;
		
		public bool useFlatShading;
		[Range(0,numSupportedFlatshadedChunkSizes-1)]
		public int flatShadedChunkSizeIndex;
	
		private int baseCells => chunkVertexSizes [useFlatShading ? flatShadedChunkSizeIndex : vertexSizeIndex] + numOfOutOfMeshVertices;

		public int numVerticesPerLine => meshWorldSize / meshScale + numOfExtraVertices;

		public int meshWorldSize => baseCells * chunkScale;
	}
}
