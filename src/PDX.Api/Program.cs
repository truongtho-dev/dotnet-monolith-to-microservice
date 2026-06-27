using Microsoft.EntityFrameworkCore;
using PDX.Api.Common;
using PDX.Api.Data;
using PDX.Api.Extensions;
using PDX.Api.Modules.Booking;
using PDX.Api.Modules.Inventory;
using PDX.Api.Modules.Payment;
using PDX.Api.Modules.Payment.MessagingAdapter;
using PDX.Core.ServiceBus;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDbContext<PdxDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("PdxDb")));

builder.Services.AddAutoMapper(typeof(Program).Assembly);

builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IBookingService, BookingService>();

// [MS-EXTRACTION] Eventing adapter: the shared Service Bus transport + the monolith's commit+publish
// seam, so Payment can consume Booking events and emit payment results over the bus (subscription
// "payment", subscribed to Booking* events — see appsettings "ServiceBus"). Opt-in: wired only when a
// real connection string is configured, so the monolith (and its integration tests) run unchanged until
// the saga is switched on.
var serviceBusConnection = builder.Configuration.GetSection("ServiceBus")["ConnectionString"];
if (!string.IsNullOrWhiteSpace(serviceBusConnection) && !serviceBusConnection.StartsWith("REPLACE_"))
{
    builder.Services.AddScoped<IPublishingSaveChanges, PaymentEventPublishingSaveChanges>();
    builder.Services.AddServiceBusTransport(builder.Configuration, typeof(Program).Assembly);
}

var app = builder.Build();

// Apply migrations on startup when the SelfMigrated flag is enabled.
app.ApplyMigrations();

// Legacy-style error handling: domain exceptions -> HTTP status codes.
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();

app.Run();

// Exposed so integration tests can use WebApplicationFactory<Program>.
public partial class Program { }
