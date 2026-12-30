using Newtonsoft.Json;

namespace BetterTcgShop.Core
{
    /// <summary>Wo und wie eine Tafel haengt. Gehoert zum Spielstand.</summary>
    public sealed class BoardState
    {
        public const float MinSize = 0.5f, MaxSize = 2.5f;

        [JsonProperty("haengt")] public bool Hung;
        /// <summary>Mitte der Tafel und Richtung von der Wand weg.</summary>
        [JsonProperty("ort")] public float[] Place = new float[3];
        [JsonProperty("richtung")] public float[] Facing = new float[3];
        [JsonProperty("groesse")] public float Size = 1;

        /// <summary>Querformat; fehlt in Dateien vor 0.14.0 und heisst dann Hochformat.</summary>
        [JsonProperty("quer")] public bool Wide;

        [JsonIgnore] public bool Usable => Hung && Good(Place) && Good(Facing) && Facing[0] * Facing[0] + Facing[2] * Facing[2] > 0.01f;

        public void Resize(int steps) => Size = System.Math.Max(MinSize, System.Math.Min(MaxSize, (float)System.Math.Round(Size + steps * 0.1f, 1)));

        private static bool Good(float[] v) => v != null && v.Length == 3 && System.Array.TrueForAll(v, x => !float.IsNaN(x) && !float.IsInfinity(x));
    }
}
