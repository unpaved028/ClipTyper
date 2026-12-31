using System.Runtime.ExceptionServices;

namespace ClipTyper.Tests
{
    /// <summary>Runs window tests on a thread that may own windows.</summary>
    internal static class StaThread
    {
        public static void Run(Action action)
        {
            Exception? caught = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    caught = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (caught != null)
            {
                ExceptionDispatchInfo.Capture(caught).Throw();
            }
        }
    }
}
