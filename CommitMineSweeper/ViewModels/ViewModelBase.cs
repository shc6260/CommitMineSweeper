using System.Threading.Tasks;
using CommitMineSweeper.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CommitMineSweeper.ViewModels
{
    public class ViewModelBase : ObservableObject
    {
        /// <summary>
        /// 실행 중인 작업이 끝날 때까지 진행 팝업을 표시합니다.
        /// </summary>
        protected Task RunInProgressAsync(string message, Task work)
            => this.ShowProgressAsync(message, work);
    }
}
