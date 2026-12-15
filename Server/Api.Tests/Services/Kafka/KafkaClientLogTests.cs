// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Gaeco.PlatformConfig.Api.Services.Kafka;

namespace Gaeco.PlatformConfig.Api.Tests.Services.Kafka;

/// <summary>What librdkafka reports, as .NET log levels: an unreachable broker only at Debug.</summary>
public class KafkaClientLogTests
{
    [Theory]
    [InlineData("FAIL", SyslogLevel.Error)]
    [InlineData("ERROR", SyslogLevel.Error)]
    [InlineData("CONNECT", SyslogLevel.Warning)]
    public void ConnectionMessages_AreDebug(string facility, SyslogLevel level) =>
        Assert.Equal(LogLevel.Debug, KafkaClientLog.Level(new LogMessage("rdkafka#producer-1", level, facility,
            "[thrd:sasl_plaintext://gaeco-broker:29092/bootstrap]: 1/1 brokers are down")));

    [Theory]
    [InlineData(SyslogLevel.Critical, LogLevel.Critical)]
    [InlineData(SyslogLevel.Error, LogLevel.Error)]
    [InlineData(SyslogLevel.Warning, LogLevel.Warning)]
    [InlineData(SyslogLevel.Notice, LogLevel.Information)]
    [InlineData(SyslogLevel.Info, LogLevel.Debug)]
    [InlineData(SyslogLevel.Debug, LogLevel.Debug)]
    public void OtherMessages_KeepTheirLevel(SyslogLevel level, LogLevel expected) =>
        Assert.Equal(expected, KafkaClientLog.Level(new LogMessage("rdkafka#producer-1", level, "CONFWARN", "message")));

    [Fact]
    public void AllBrokersDown_IsDebug() =>
        Assert.Equal(LogLevel.Debug, KafkaClientLog.Level(new Error(ErrorCode.Local_AllBrokersDown, "1/1 brokers are down", false)));

    [Fact]
    public void FatalErrors_AreErrors() =>
        Assert.Equal(LogLevel.Error, KafkaClientLog.Level(new Error(ErrorCode.Local_Fatal, "fatal", true)));

    /// <summary>The admin client of the server writes into the logger, not to stderr.</summary>
    [Fact]
    public void Write_LogsIntoTheLogger()
    {
        var logger = new ListLogger<KafkaAclManager>();

        KafkaClientLog.Write(logger, new LogMessage("rdkafka#producer-1", SyslogLevel.Error, "FAIL", "Connect failed"));
        KafkaClientLog.Write(logger, new Error(ErrorCode.Local_AllBrokersDown, "1/1 brokers are down", false));

        Assert.Equal(2, logger.Entries.Count);
        Assert.All(logger.Entries, entry => Assert.Equal(LogLevel.Debug, entry.Level));
        Assert.Contains("Connect failed", logger.Entries[0].Message);
    }
}
