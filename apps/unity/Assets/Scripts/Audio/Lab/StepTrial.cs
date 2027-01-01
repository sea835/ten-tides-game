namespace TenTides.Audio.Lab
{
    /// <summary>Bài tự chấm: <see cref="Rounds"/> lượt nghe bước chân ở hướng ngẫu nhiên, chọn 1 trong 8 hướng. Đạt khi đúng ≥ 8/10.</summary>
    public sealed class StepTrial
    {
        public const int Rounds = 10;
        public const int Pass = 8;
        public static readonly float[] Distances = { 5f, 12f, 22f };

        private readonly System.Random _rng;

        public int Round { get; private set; }
        public int Score { get; private set; }
        public int Direction { get; private set; }
        public float Distance { get; private set; }
        public bool Done => Round >= Rounds;

        public StepTrial(System.Random rng)
        {
            _rng = rng;
            Next();
        }

        private void Next()
        {
            Direction = _rng.Next(AudioLabCatalog.DirectionCount);
            Distance = Distances[_rng.Next(Distances.Length)];
        }

        /// <summary>Chấm câu trả lời của lượt này rồi sang lượt sau. Đã xong thì không làm gì.</summary>
        public bool Answer(int direction)
        {
            if (Done) return false;
            bool right = direction == Direction;
            if (right) Score++;
            Round++;
            if (!Done) Next();
            return right;
        }
    }
}
