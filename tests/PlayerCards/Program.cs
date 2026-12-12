using System;
using ValheimNewUI;

static void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    Console.WriteLine($"PASS {name}");
}

var exchange = new PortraitExchange();
Check(!exchange.Accept(1) && !exchange.Accept(0), "ignore unsolicited portraits");
Check(exchange.ShouldRequest(1, 0) && !exchange.ShouldRequest(1, 2), "throttle repeated status updates");
Check(exchange.ShouldRequest(1, 5), "retry a lost response");
Check(!exchange.ShouldRequest(2, 6) && !exchange.Accept(1) && !exchange.Accept(2), "invalidate stale requests");
Check(exchange.ShouldRequest(2, 10) && exchange.Accept(2) && !exchange.Accept(2), "accept a matching portrait once");
Check(!exchange.ShouldRequest(2, 15), "reuse a cached portrait");
Check(!exchange.ShouldRequest(0, 16) && exchange.ShouldRequest(2, 17), "forget a withdrawn portrait");
Check(!exchange.ShouldRequest(0, 18) && !exchange.Accept(2), "withdrawal cancels an outstanding request");
