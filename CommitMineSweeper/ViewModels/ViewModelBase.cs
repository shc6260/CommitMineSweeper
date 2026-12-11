using System;
using System.Threading.Tasks;
using CommitMineSweeper.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CommitMineSweeper.ViewModels
{
    public class ViewModelBase : ObservableObject
    {
        protected Task<T> RunInProgressAsync<T>(string message, Func<T> work)
            => this.ShowProgressAsync(message, work);
    }
}
