using Invoklet.Contracts;
using Invoklet.Secrets;

namespace Invoklet.Services.Secrets;

/// <summary>Writes a secret only to the store version against which the script was authorized.</summary>
internal sealed class ScriptSecretWriter(ISecretStore store,
    Func<SecretAccess, CancellationToken, Task<bool>> authorize, Func<SecretAccess, Task> created)
{
    internal async Task<bool> SaveAsync(SecretAccess access, string? value, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var snapshot = await Task.Run(store.LoadSnapshot, cancellationToken);
            var secrets = snapshot.Secrets.ToList();
            var index = secrets.FindIndex(secret => string.Equals(secret.Name, access.Name, StringComparison.OrdinalIgnoreCase));
            // A user's answer fills a missing value without replacing a value saved while the prompt was open.
            if (!access.IsSave && (index >= 0 || value is null)) return true;

            var change = index < 0 ? SecretChange.None : value is null ? SecretChange.Remove : SecretChange.Replace;
            var request = access with { Change = change };
            if (!await authorize(request, cancellationToken)) return false;
            if (value is null && index < 0) return true;

            if (value is null) secrets.RemoveAt(index);
            else if (index < 0) secrets.Add(new Secret(access.Name, value));
            else secrets[index] = secrets[index] with { Value = value };

            try
            {
                await Task.Run(() => store.Save(secrets, snapshot.Version), cancellationToken);
            }
            catch (SecretStoreConflictException) when (attempt < 3)
            {
                continue;
            }

            if (access.IsSave && change == SecretChange.None) await created(request);
            return true;
        }
    }
}
