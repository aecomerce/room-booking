using Microsoft.Extensions.DependencyInjection;
using RoomBooking.Application.Abstractions;
using RoomBooking.ConsoleClient.Notifications;
using RoomBooking.ConsoleClient.Services;
using RoomBooking.ConsoleClient.Ui;
using RoomBooking.Infrastructure;

var services = new ServiceCollection();

services.AddRoomBooking("Data Source=roombooking.db");
services.AddSingleton<INotificationSender, ConsoleNotificationSender>();
services.AddScoped<UserDirectory>();
services.AddScoped<ConsoleMenu>();

using var provider = services.BuildServiceProvider();
using (var initScope = provider.CreateScope())
{
    var db = initScope.ServiceProvider.GetRequiredService<RoomBookingDbContext>();
    db.Database.EnsureCreated();
}

using var scope = provider.CreateScope();
var menu = scope.ServiceProvider.GetRequiredService<ConsoleMenu>();
menu.Run();
