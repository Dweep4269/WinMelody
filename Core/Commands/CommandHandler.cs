using System;
using System.Threading.Tasks;

namespace BudsTrayApp.Core.Commands
{
    public interface ICommandHandler<in TOptions>
    {
        Task ExecuteAsync(TOptions options);
    }

    public abstract class CommandHandler<TOptions> : ICommandHandler<TOptions>
    {
        public async Task ExecuteAsync(TOptions options)
        {
            Validate(options);
            await HandleAsync(options);
        }

        protected virtual void Validate(TOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
        }

        protected abstract Task HandleAsync(TOptions options);
    }
}
