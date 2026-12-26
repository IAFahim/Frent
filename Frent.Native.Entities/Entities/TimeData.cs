namespace Unity.Core
{
    public readonly struct TimeData
    {
        public readonly double ElapsedTime;
        public readonly float DeltaTime;

        public TimeData(double elapsedTime, float deltaTime)
        {
            ElapsedTime = elapsedTime;
            DeltaTime = deltaTime;
        }
    }
}
