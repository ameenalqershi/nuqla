using System.Net;
using Microsoft.Extensions.Configuration;
using Nuqla.Application.Common;
using Nuqla.Contracts.V1;
using Nuqla.Infrastructure.Geography;

namespace Nuqla.IntegrationTests.Geography;

public sealed class MapsResponseBudgetTests
{
    private const int Limit=2*1024*1024;
    private static IConfiguration Config()=>new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string,string?>{["Maps:GoogleApiKey"]="test-only"}).Build();

    private static async Task Call(HttpClient client,string operation,CancellationToken ct)
    {
        var locations=new GoogleLocationProvider(client,Config());
        var roads=new GoogleRoadRouteProvider(client,Config(),TimeProvider.System);
        switch(operation)
        {
            case "search": await locations.SearchAsync(new PlaceQuery("Test",null),null,20,ct); break;
            case "reverse": await locations.ReverseAsync(new GeoPoint(15.3,44.2),ct); break;
            case "route": await roads.ComputeAsync(new(15.3,44.2),new(15.4,44.3),ct); break;
            default: await roads.ComputeGeometryAsync(new(15.3,44.2),new(15.4,44.3),ct); break;
        }
    }

    [Theory]
    [InlineData("search",true)]
    [InlineData("reverse",false)]
    [InlineData("route",true)]
    [InlineData("geometry",false)]
    public async Task Oversized_response_is_rejected_before_full_body_read(string operation,bool declared)
    {
        var stream=new BudgetStream(Limit*3);
        using var client=new HttpClient(new Handler(()=>Response(stream,declared?Limit*3:null)));
        var fault=await Assert.ThrowsAsync<AppFault>(()=>Call(client,operation,default));
        Assert.Equal(503,fault.Status);
        Assert.Equal("maps_unavailable",fault.Code);
        Assert.Equal(declared?0:Limit+1,stream.ReadBytes);
        Assert.True(stream.Disposed);
    }

    [Theory]
    [InlineData("search")]
    [InlineData("reverse")]
    [InlineData("route")]
    [InlineData("geometry")]
    public async Task Slow_body_is_bounded_by_same_deadline_as_headers(string operation)
    {
        var stream=new BudgetStream(10,stall:true);
        using var client=new HttpClient(new Handler(()=>Response(stream,null)))
        {Timeout=TimeSpan.FromMilliseconds(150)};
        var fault=await Assert.ThrowsAsync<AppFault>(()=>Call(client,operation,default));
        Assert.Equal(503,fault.Status);
        Assert.True(stream.Disposed);
    }

    [Theory]
    [InlineData("search")]
    [InlineData("route")]
    public async Task Caller_cancellation_during_body_read_is_not_translated_to_503(string operation)
    {
        var stream=new BudgetStream(10,stall:true);
        using var client=new HttpClient(new Handler(()=>Response(stream,null)));
        using var cts=new CancellationTokenSource();
        var task=Call(client,operation,cts.Token);
        await stream.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>task);
        Assert.True(stream.Disposed);
    }

    [Fact]
    public async Task Valid_json_at_exact_byte_limit_is_accepted()
    {
        var json="{}"+new string(' ',Limit-2);
        using var client=new HttpClient(new Handler(()=>new HttpResponseMessage(HttpStatusCode.OK)
            {Content=new StringContent(json)}));
        var result=await new GoogleLocationProvider(client,Config())
            .SearchAsync(new PlaceQuery("Test",null),null,20,default);
        Assert.Empty(result.Items);
    }

    private static HttpResponseMessage Response(Stream stream,long? length)
    {
        var content=new StreamContent(stream);
        content.Headers.ContentLength=length;
        return new(HttpStatusCode.OK){Content=content};
    }
    private sealed class Handler(Func<HttpResponseMessage> respond):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>
            Task.FromResult(respond());
    }
    private sealed class BudgetStream(int size,bool stall=false):Stream
    {
        public int ReadBytes{get;private set;}
        public bool Disposed{get;private set;}
        public TaskCompletionSource Started{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override bool CanRead=>true;
        public override bool CanSeek=>false;
        public override bool CanWrite=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken ct=default)
        {
            Started.TrySetResult();
            if(stall) await Task.Delay(Timeout.Infinite,ct);
            ct.ThrowIfCancellationRequested();
            var count=Math.Min(size-ReadBytes,buffer.Length);
            buffer.Span[..count].Fill((byte)' ');
            ReadBytes+=count;
            return count;
        }
        protected override void Dispose(bool disposing){Disposed=true;base.Dispose(disposing);}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override void Flush()=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    }
}
