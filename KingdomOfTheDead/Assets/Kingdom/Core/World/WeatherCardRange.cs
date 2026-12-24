namespace Kotd.Core
{
    /// <summary>
    /// Префикс неизменённой последовательности карточек дождя/снега.
    /// Ранг (i+.5)/1500 — возрастающий, shader показывает только rank <= amount.
    /// Выбор меньшего префикса убирает только заведомо скрытые карточки.
    /// </summary>
    public static class WeatherCardRange
    {
        public const int Total = 1500, Low = 675, Medium = 1125, Submeshes = 3;
        public static float Rank(int index) => (index + .5f) / Total;
        public static int Submesh(float amount) => amount <= .45f ? 0 : amount <= .75f ? 1 : 2;
        public static int Count(int submesh) => submesh == 0 ? Low : submesh == 1 ? Medium : Total;
        public static int IndexCount(int submesh) => Count(submesh) * 6;

        /// <summary>Тот же winding и порядок карточек/вершин, что и раньше.</summary>
        public static int[] Indices()
        {
            var result = new int[Total * 6];
            for (int i = 0; i < Total; i++)
            {
                int v = i * 4, t = i * 6;
                result[t] = v; result[t + 1] = v + 1; result[t + 2] = v + 2;
                result[t + 3] = v; result[t + 4] = v + 2; result[t + 5] = v + 3;
            }
            return result;
        }
    }
}
