using System.Threading.Tasks;
using CommitMineSweeper.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CommitMineSweeper.ViewModels
{
    public class ViewModelBase : ObservableObject
    {
        protected ViewModelBase(ViewModelBase parentViewModel = null)
        {
            ParentViewModel = parentViewModel;
        }

        /// <summary>
        /// 자신이 창에 직접 연결되지 않았을 때 소유 창을 찾는 데 사용하는 부모입니다.
        /// </summary>
        internal ViewModelBase ParentViewModel { get; }

        /// <summary>
        /// 실행 중인 작업이 끝날 때까지 진행 팝업을 표시합니다.
        /// </summary>
        protected Task RunInProgressAsync(string message, Task work)
            => this.ShowProgressAsync(message, work);
    }
}
