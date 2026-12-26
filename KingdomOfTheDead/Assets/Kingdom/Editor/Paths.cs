namespace Kotd.EditorTools
{
    /// <summary>Где лежат исходники и куда пишет сборщик. Исходники комплекта он только читает.</summary>
    static class Paths
    {
        public const string Map = "Assets/Veyrholm/", Data = Map + "MapData/", Kingdom = "Assets/Kingdom/", East = Kingdom + "Map/";
        public const string Structures = Kingdom + "Buildings/FBX/", Hero = Kingdom + "Characters/Hero/", Zombies = Kingdom + "Characters/Zombies/", Villagers = Kingdom + "Characters/Villagers/", Horse = Kingdom + "Characters/Horse/", Steed = Horse + "Sleipner/", Animals = Kingdom + "Characters/Animals/", Dragon = Kingdom + "Characters/Dragon/", Royals = Kingdom + "Characters/Royals/", Realms = Kingdom + "Realms/FBX/", RealmArt = Kingdom + "Realms/Textures/";
        public const string Terrain = Map + "Terrain/Veyrholm_Terrain_Water_V5.fbx", Roads = Map + "Settlement/Veyrholm_Village_Roads_Foundations_V5.fbx";
        public const string Calibration = Data + "Coordinate_Check.fbx";

        /// <summary>Всё собранное. Папку можно удалить целиком: меню Kingdom создаст её заново.</summary>
        public const string Generated = Kingdom + "Generated/";
        public const string Meshes = Generated + "Meshes/", Materials = Generated + "Materials/", Pipelines = Generated + "Pipelines/";
        public const string Content = Generated + "GameContent.asset", Scene = Generated + "Kingdom.unity";

        public const string Package = "com.kingdomofthedead.veyrholm";
        public const string Apk = "Builds/KingdomOfTheDead.apk";
        public const string Desktop = "Builds/Desktop/";
    }
}
