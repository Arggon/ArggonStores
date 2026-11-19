using System.Collections.Concurrent;
using System.Threading;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Docker-free checks for the Gate-locked retain/release protocol on
/// <see cref="SharedPostgreSqlContainer"/>. Does not touch
/// <see cref="SharedPostgreSqlContainer.Container"/> so these tests run on hosts
/// without Docker; CI still exercises real dispose via the rest of Api.Tests.
/// </summary>
/// <remarks>
/// The retain count is process-global, and DB fixtures retain/release it while they initialize
/// and dispose. Since the template-database change makes every fixture await one shared
/// template, those retain/release transitions now cluster, so an exact-count assertion is only
/// sound when no other collection is running: <c>DisableParallelization</c> keeps this
/// collection alone on the process.
/// </remarks>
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
        // Outer lease so a last-release from this storm cannot dispose a container
        // another fixture may hold (and so we never need Docker here).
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
        // Floor: one lease we own for the duration. Extra Retain then race a Release
        // (would be last if floor were absent) against another Retain — Gate re-check
        // must keep the count non-negative and consistent.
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

        // One of the two setup retains was released by releaseTask; one remains.
        Assert.Equal(afterSetup - 1, SharedPostgreSqlContainer.RetainCount);

        await SharedPostgreSqlContainer.ReleaseAsync();
    }
}
