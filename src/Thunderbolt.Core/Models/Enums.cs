namespace Thunderbolt.Core.Models;

public enum TestStatus
{
    Created,
    Initializing,
    Running,
    Stopping,
    Completed,
    Failed,
    Cancelled
}

public enum WorkerStatus
{
    Joining,
    Active,
    Draining,
    Left,
    Unreachable
}

public enum VirtualUserStatus
{
    Spawning,
    Running,
    Completed,
    Failed
}

public enum LoadProfileType
{
    RampUp,
    Constant,
    Steps,
    Spike,
    Custom
}

public enum ProtocolType
{
    Http,
    Grpc,
    WebSocket,
    Mqtt,
    Amqp,
    RawTcp,
    RawUdp,
    Custom
}
