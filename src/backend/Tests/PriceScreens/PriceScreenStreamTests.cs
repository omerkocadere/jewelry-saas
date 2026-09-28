using System.Net.ServerSentEvents;
using System.Text.Json;
using KuyumSmart.Api.Common;
using KuyumSmart.Application.Common;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Application.PriceScreens.GetScreen;
using KuyumSmart.Application.PriceScreens.Touch;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>
/// The TV trusts its figures for as long as the stream keeps talking. So the stream may only keep
/// talking while it can still answer for them.
/// </summary>
public class PriceScreenStreamTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly PriceScreenDto Board = new(
        "Goldman",
        "Avcılar",
        null,
        PriceScreenTheme.Dark,
        null,
        DisplayCurrency.TRY,
        [],
        Start,
        Start
    );

    /// <summary>
    /// The database unreachable, every tick throwing: a ping would tell the TV its figures still stand,
    /// and it would show them under a green dot for as long as the outage lasted.
    /// </summary>
    [Fact]
    public async Task WhileEveryTickFails_TheStreamFallsSilent()
    {
        var time = new FakeTimeProvider(Start);
        using var stop = new CancellationTokenSource();
        await using var events = Stream(time, _ => throw new TimeoutException("the database is unreachable"), stop.Token);
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        await RunForAsync(time, TimeSpan.FromMinutes(2));

        var sentSomething = next.IsCompleted;
        await stop.CancelAsync();
        Assert.False(sentSomething, $"sent a {(await next ? events.Current.EventType : "nothing")}");
    }

    [Fact]
    public async Task WhileTicksAnswer_AQuietBoardIsVouchedForByAPing()
    {
        var time = new FakeTimeProvider(Start);
        await using var events = Stream(time, _ => Result.Success(Board), CancellationToken.None);
        Assert.True(await events.MoveNextAsync());

        var next = events.MoveNextAsync().AsTask();
        await RunForAsync(time, TimeSpan.FromSeconds(33));

        Assert.True(next.IsCompleted && next.Result);
        Assert.Equal(SseEventTypes.Ping, events.Current.EventType);
    }

    private static IAsyncEnumerator<SseItem<string>> Stream(
        TimeProvider time,
        Func<GetPriceScreenQuery, Result<PriceScreenDto>> answer,
        CancellationToken stop
    )
    {
        var scopes = new ServiceCollection()
            .AddSingleton<ISender>(new ScreenSender(answer))
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        return PriceScreenStream
            .Run(Board, 11, scopes, time, Json, NullLogger.Instance, stop, CancellationToken.None)
            .GetAsyncEnumerator(CancellationToken.None);
    }

    /// <summary>Moves the clock a tick at a time, letting the loop run between steps.</summary>
    private static async Task RunForAsync(FakeTimeProvider time, TimeSpan span)
    {
        for (var elapsed = TimeSpan.Zero; elapsed < span; elapsed += TimeSpan.FromSeconds(1))
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2);
        }
    }

    /// <summary>Answers the screen's two questions — the board, and the presence stamp.</summary>
    private sealed class ScreenSender(Func<GetPriceScreenQuery, Result<PriceScreenDto>> answer) : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            request switch
            {
                GetPriceScreenQuery query => Task.FromResult((TResponse)(object)answer(query)),
                TouchPriceScreenCommand => Task.FromResult((TResponse)(object)Result.Success()),
                _ => throw new NotSupportedException(request.GetType().Name),
            };

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest => throw new NotSupportedException();

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
