using System.Collections.Concurrent;
using System.Threading;

namespace ArggonStores.Tests.Common;














[CollectionDefinition("SharedPostgreSqlContainerConcurrency", DisableParallelization = true)]
public sealed class SharedPostgreSqlContainerConcurrencyCollection
{
}

[Collection("SharedPostgreSqlContainerConcurrency")]
public sealed class SharedPostgreSqlContainerConcurrencyTests
{
    [Fact]
    public async Task RetainRelease_Storm_KeepsCountConsistent()
    {


        SharedPostgreSqlContainer.Retain();
        var baseline = SharedPostgreSqlContainer.RetainCount;
        Assert.True(baseline >= 1);

        const int workers = 32;
        const int rounds = 100;
        var errors = new ConcurrentBag<Exception>();
        var tasks = Enumerable.Range(0, workers).Select(_ => Task.Run(async () =>
        {
            try
            {
                for (var i = 0; i < rounds; i++)
                {
                    SharedPostgreSqlContainer.Retain();
                    await SharedPostgreSqlContainer.ReleaseAsync();
                }
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        })).ToArray();

        await Task.WhenAll(tasks);

        Assert.True(errors.IsEmpty, string.Join(Environment.NewLine, errors.Select(e => e.ToString())));
        Assert.Equal(baseline, SharedPostgreSqlContainer.RetainCount);

        await SharedPostgreSqlContainer.ReleaseAsync();
    }

    [Fact]
    public async Task ConcurrentRetain_AgainstWouldBeLastRelease_DoesNotCorruptCount()
    {



        SharedPostgreSqlContainer.Retain();
        SharedPostgreSqlContainer.Retain();
        var afterSetup = SharedPostgreSqlContainer.RetainCount;
        Assert.True(afterSetup >= 2);

        var barrier = new Barrier(2);
        Exception? error = null;

        var releaseTask = Task.Run(async () =>
        {
            barrier.SignalAndWait(TimeSpan.FromSeconds(30));
            await SharedPostgreSqlContainer.ReleaseAsync();
        });

        var retainTask = Task.Run(async () =>
        {
            try
            {
                barrier.SignalAndWait(TimeSpan.FromSeconds(30));
                SharedPostgreSqlContainer.Retain();
                await SharedPostgreSqlContainer.ReleaseAsync();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });

        await Task.WhenAll(releaseTask, retainTask);
        Assert.Null(error);


        Assert.Equal(afterSetup - 1, SharedPostgreSqlContainer.RetainCount);

        await SharedPostgreSqlContainer.ReleaseAsync();
    }
}
