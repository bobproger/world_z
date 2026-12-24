using System;
using UnityEngine;

namespace Kotd.Game
{
    /// <summary>Точное соответствие import material slots одного LOD. Общие материалы, не экземпляры NPC.</summary>
    [Serializable]
    public sealed class ActorMaterialSlots
    {
        public Material[] Shared;
    }

    [Serializable]
    public sealed class ApprovedActorLod
    {
        public GameObject Source;
        public ActorMaterialSlots[] Looks;
    }

    /// <summary>Три сетки на том же скелете; выбирается одна. Наличие Art не обязательно.</summary>
    [Serializable]
    public sealed class ApprovedActorVisual
    {
        public ApprovedActorLod[] Lods;
        public float OuterScale = 1f;
        public bool Horse;
    }
}
