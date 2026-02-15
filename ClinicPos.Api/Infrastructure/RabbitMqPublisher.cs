using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace ClinicPos.Api.Infrastructure;

public sealed class RabbitMqOptions
{
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string PatientCreatedQueueName { get; set; } = "clinic.patient.created";
    public string AppointmentCreatedQueueName { get; set; } = "clinic.appointment.created";
}

public interface IEventPublisher
{
    Task PublishPatientCreatedAsync(object payload, CancellationToken cancellationToken);
    Task PublishAppointmentCreatedAsync(object payload, CancellationToken cancellationToken);
}

public sealed class RabbitMqPublisher(IOptions<RabbitMqOptions> options) : IEventPublisher
{
    private readonly RabbitMqOptions _options = options.Value;

    public Task PublishPatientCreatedAsync(object payload, CancellationToken cancellationToken)
    {
        return PublishAsync(_options.PatientCreatedQueueName, payload, cancellationToken);
    }

    public Task PublishAppointmentCreatedAsync(object payload, CancellationToken cancellationToken)
    {
        return PublishAsync(_options.AppointmentCreatedQueueName, payload, cancellationToken);
    }

    private Task PublishAsync(string queueName, object payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var factory = new ConnectionFactory
        {
            HostName = _options.HostName,
            Port = _options.Port,
            UserName = _options.UserName,
            Password = _options.Password
        };

        using var connection = factory.CreateConnection();
        using var channel = connection.CreateModel();

        channel.QueueDeclare(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));

        var properties = channel.CreateBasicProperties();
        properties.Persistent = true;

        channel.BasicPublish(
            exchange: string.Empty,
            routingKey: queueName,
            basicProperties: properties,
            body: body);

        return Task.CompletedTask;
    }
}