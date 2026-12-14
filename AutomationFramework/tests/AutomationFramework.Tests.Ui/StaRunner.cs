using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace AutomationFramework.Tests.Ui;

/// <summary>把测试正文放到专用 STA 线程的 Dispatcher 上执行，等待其真正完成后把异常原样抛回测试线程。</summary>
internal static class StaRunner
{
    private static readonly Lazy<Dispatcher> SharedDispatcher = new(CreateDispatcher, LazyThreadSafetyMode.ExecutionAndPublication);

    public static void Run(Func<Task> test)
    {
        var dispatcher = SharedDispatcher.Value;
        Exception? error = null;
        var completed = new ManualResetEventSlim();

        dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(async () =>
        {
            try
            {
                await test();
            }
            catch (Exception exception)
            {
                error = exception;
            }
            finally
            {
                completed.Set();
            }
        }));

        if (!completed.Wait(TimeSpan.FromMinutes(6)))
        {
            throw new TimeoutException("视图测试在 6 分钟内未完成。");
        }

        if (error is not null)
        {
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }

    private static Dispatcher CreateDispatcher()
    {
        Dispatcher? dispatcher = null;
        var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "AutomationFramework.UI.Tests.STA"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }
}
