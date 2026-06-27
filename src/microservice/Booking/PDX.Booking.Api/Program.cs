using Microsoft.EntityFrameworkCore;
using PDX.Booking;
using PDX.Core.Errors;
using PDX.Core.Validation;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers(options => options.Filters.Add<ModelValidationFilter>());
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddGlobalExceptionHandler();          // IExceptionHandler -> ProblemDetail
builder.Services.AddBookingInfrastructure(builder.Configuration); // DB, Service Bus publisher/consumer, handlers

var app = builder.Build();

app.UseGlobalExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();

app.Run();
