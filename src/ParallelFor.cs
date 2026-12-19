using System;
using System.Threading;

namespace IHateAnimatingLiquidInStudioAndAllOtherLiquidSimulationsRunLikeAssSoIVibecodedThisPlugin
{
    /// <summary>
    /// A reusable worker pool for the solver's per-particle passes.
    ///
    /// Every expensive loop in the solver reads shared arrays and writes only its own particle's
    /// slot, so splitting the index range across threads needs no locking at all. A hand-rolled
    /// pool rather than the task library because the threads are created once and then parked: at
    /// sixty steps a second, the scheduling and allocation cost of queueing tasks is a real
    /// fraction of the work being queued.
    ///
    /// Below the threshold the range runs inline - waking three threads to process two hundred
    /// particles costs more than simply doing it.
    /// </summary>
    internal static class ParallelFor
    {
        private const int Threshold = 384;

        private static Thread[] _threads;
        private static ManualResetEvent[] _start;
        private static ManualResetEvent[] _done;
        private static Action<int, int> _body;
        private static int _count;
        private static int _workers;
        private static volatile bool _shutdown;

        private static int WorkerCount()
        {
            // Leave the main thread and the game's own threads room. Past four, the fluid is no
            // longer what the frame is waiting on.
            return Math.Max(1, Math.Min(4, Environment.ProcessorCount - 2));
        }

        private static void Ensure()
        {
            if (_threads != null) return;

            _workers = WorkerCount();
            _threads = new Thread[_workers];
            _start = new ManualResetEvent[_workers];
            _done = new ManualResetEvent[_workers];

            for (int w = 0; w < _workers; w++)
            {
                int index = w;
                _start[w] = new ManualResetEvent(false);
                _done[w] = new ManualResetEvent(false);
                _threads[w] = new Thread(() => Loop(index))
                {
                    IsBackground = true,        // must never keep the game alive on exit
                    Name = "GooWorker" + index,
                };
                _threads[w].Start();
            }
        }

        private static void Loop(int index)
        {
            while (!_shutdown)
            {
                _start[index].WaitOne();
                _start[index].Reset();
                if (_shutdown) return;

                try
                {
                    Slice(index + 1, out int from, out int to);   // slice 0 runs on the caller
                    if (to > from) _body(from, to);
                }
                catch (Exception e)
                {
                    // A worker that dies silently would leave the fluid subtly wrong with no clue
                    // why, and an unhandled exception here would take the thread down for good.
                    GooPlugin.Log.LogError("Goo worker failed: " + e);
                }
                finally
                {
                    _done[index].Set();
                }
            }
        }

        private static void Slice(int slice, out int from, out int to)
        {
            int slices = _workers + 1;
            int per = _count / slices;
            int remainder = _count % slices;

            from = slice * per + Math.Min(slice, remainder);
            to = from + per + (slice < remainder ? 1 : 0);
        }

        public static void Run(int count, Action<int, int> body) { Run(count, body, Threshold); }

        public static void Run(int count, Action<int, int> body, int threshold)
        {
            if (count <= 0) return;

            // once shut down, new workers would leave at once and be waited for forever
            if (count < threshold || _shutdown)
            {
                body(0, count);
                return;
            }

            Ensure();

            _body = body;
            _count = count;

            for (int w = 0; w < _workers; w++)
            {
                _done[w].Reset();
                _start[w].Set();
            }

            // The caller takes the first slice rather than idling, so three spawned threads give
            // four slices of throughput.
            Slice(0, out int from, out int to);
            if (to > from) body(from, to);

            for (int w = 0; w < _workers; w++) _done[w].WaitOne();
            _body = null;
        }

        public static void Shutdown()
        {
            if (_threads == null) return;
            _shutdown = true;
            foreach (var signal in _start) signal.Set();
            _threads = null;
        }
    }
}
