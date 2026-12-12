using System.Security.Cryptography;
using Loom.Models;
using Microsoft.AspNetCore.Identity;

namespace Loom.Services;

internal static class DemoAdmin
{
    public static async Task PrepareAsync(UserManager<ApplicationUser> users)
    {
        const string login = "LoomDemo";
        var user = await users.FindByNameAsync(login);
        if (user != null && !await users.IsInRoleAsync(user, "Admin"))
            throw new InvalidOperationException("Логин LoomDemo уже занят в демонстрационной базе.");

        // A fresh local credential per process, never written into the source or config.
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(10)) + "a1!";
        if (user == null)
        {
            user = new ApplicationUser { UserName = login, FirstName = "Демо", LastName = "Loom" };
            Ensure(await users.CreateAsync(user, password));
            Ensure(await users.AddToRoleAsync(user, "Admin"));
        }
        else
        {
            Ensure(await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), password));
            Ensure(await users.SetLockoutEndDateAsync(user, null));
            Ensure(await users.ResetAccessFailedCountAsync(user));
        }
        Console.WriteLine($"Локальная демонстрация — http://127.0.0.1:5220\nЛогин {login}\nПароль на этот запуск {password}");
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Code)));
    }
}
