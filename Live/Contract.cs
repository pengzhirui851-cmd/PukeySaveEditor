using System;
namespace Pukey
{
    internal interface ILiveEngine : IDisposable
    {
        int GamePid {get;}
        LiveView Poll();
        void Apply(int row,int value);
        void TickLocks(bool coins, bool alcohol);
    }

    internal class LiveView
    {
        public int?[] Values = new int?[5];
        public int[] Max = new[]{999,99,20,99999,99};
        public int[] Min = new[]{0,1,1,0,0};
        public string Status;
        public bool CanWrite;
        public string Session;
    }
}
