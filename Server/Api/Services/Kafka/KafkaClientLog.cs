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

namespace Gaeco.PlatformConfig.Api.Services.Kafka;

/// <summary>
/// Writes what librdkafka reports into the .NET log. A broker that cannot be reached is reported per connection
/// attempt, so these messages are debug output; the failed operation itself is reported once by its caller.
/// </summary>
internal static class KafkaClientLog
{
    // librdkafka's facilities for a failed or lost connection.
    private static readonly HashSet<string> ConnectionFacilities = new(StringComparer.OrdinalIgnoreCase)
    {
        "FAIL", "ERROR", "CONNECT", "BROKERFAIL",
    };

    public static LogLevel Level(LogMessage message) =>
        ConnectionFacilities.Contains(message.Facility) ? LogLevel.Debug : message.Level switch
        {
            SyslogLevel.Emergency or SyslogLevel.Alert or SyslogLevel.Critical => LogLevel.Critical,
            SyslogLevel.Error => LogLevel.Error,
            SyslogLevel.Warning => LogLevel.Warning,
            SyslogLevel.Notice => LogLevel.Information,
            _ => LogLevel.Debug,
        };

    /// <summary>Non-fatal errors, such as all brokers down, are retried by librdkafka itself.</summary>
    public static LogLevel Level(Error error) => error.IsFatal ? LogLevel.Error : LogLevel.Debug;

    public static void Write(ILogger logger, LogMessage message) =>
        logger.Log(Level(message), "librdkafka {Client} {Facility}: {Message}", message.Name, message.Facility, message.Message);

    public static void Write(ILogger logger, Error error) =>
        logger.Log(Level(error), "librdkafka: {Reason} ({Code})", error.Reason, error.Code);
}
