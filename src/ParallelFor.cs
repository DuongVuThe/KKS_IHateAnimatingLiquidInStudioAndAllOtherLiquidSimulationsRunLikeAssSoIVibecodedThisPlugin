// Open source under the GNU GPL, version 3, with extra permissions: see LICENSE and LICENSE-EXTRA.md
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
    ///
    /// 0.18.0: a frame has some twenty of these loops, a few microseconds apart. A worker that is done looks out
    /// for the next one for a moment before it goes to sleep, so most of them start without waking anybody.
    /// </summary>
    internal static class ParallelFor
    {
        private const int Threshold = 384;
        /// <summary>How long a worker looks out for more before it sleeps: some 30 to 60 microseconds.</summary>
        private const int Awake = 150;

        private static Thread[] _threads;
        private static AutoResetEvent[] _start;
        private static int[] _asleep;
        private static Action<int, int> _body;
        private static int _count;
        private static int _workers;
        private static volatile int _job;          // goes up by one with each loop
        private static int _left;                  // workers not done with it yet
        private static volatile bool _shutdown;

        /// <summary>Most workers (set by the tests before the first loop runs).</summary>
#if KKS
        internal static int Most = 4;
#else
        // 0.20.1: KK's old runtime takes about twice as long over the same loops, so more workers are worth their waking
        // there (a tenth of a burst's frame); half the processor's threads at most
        internal static int Most = Math.Max(4, Math.Min(8, Environment.ProcessorCount / 2));
#endif

        private static int WorkerCount()
        {
            // leave the main thread and the game's own threads room
            return Math.Max(1, Math.Min(Most, Environment.ProcessorCount - 2));
        }

        private static void Ensure()
        {
            if (_threads != null) return;

            _workers = WorkerCount();
            _threads = new Thread[_workers];
            _start = new AutoResetEvent[_workers];
            _asleep = new int[_workers];

            for (int w = 0; w < _workers; w++)
            {
                int index = w;
                _start[w] = new AutoResetEvent(false);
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
            int seen = 0;
            while (!_shutdown)
            {
                for (int spin = 0; _job == seen && spin < Awake; spin++) Thread.SpinWait(20);
                while (_job == seen && !_shutdown)
                {
                    // says it sleeps, then looks once more: either it sees the job, or the job's maker sees it asleep
                    Interlocked.Exchange(ref _asleep[index], 1);
                    if (_job == seen && !_shutdown) _start[index].WaitOne();
                    Interlocked.Exchange(ref _asleep[index], 0);
                }
                if (_shutdown) return;
                // one job at a time: the next is not made before all are done with this one
                seen = _job;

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
                    Interlocked.Decrement(ref _left);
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

        /// <summary>Into how many parts a loop is split.</summary>
        public static int Slices { get { Ensure(); return _workers + 1; } }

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
            Interlocked.Exchange(ref _left, _workers);
#pragma warning disable 420
            Interlocked.Increment(ref _job);
#pragma warning restore 420
            for (int w = 0; w < _workers; w++)
                if (Interlocked.CompareExchange(ref _asleep[w], 0, 0) == 1) _start[w].Set();

            // The caller takes the first slice rather than idling, so three spawned threads give
            // four slices of throughput.
            try
            {
                Slice(0, out int from, out int to);
                if (to > from) body(from, to);
            }
            finally
            {
                // also when the caller's own part failed: nobody may still be at work when the next loop is made
                for (int spin = 0; Interlocked.CompareExchange(ref _left, 0, 0) > 0 && !_shutdown; spin++)
                    if (spin < 400) Thread.SpinWait(20); else Thread.Sleep(0);
                _body = null;
            }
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
