using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BudsTrayApp.Core.Models
{
    public partial class BluetoothDeviceItem : ObservableObject
    {
        [ObservableProperty]
        private string _id = string.Empty;

        [ObservableProperty]
        private string _name = string.Empty;

        [ObservableProperty]
        private bool _isConnected;
        
        public BluetoothDeviceItem(string id, string name, bool isConnected)
        {
            Id = id;
            Name = name;
            IsConnected = isConnected;
        }

        public override bool Equals(object? obj)
        {
            if (obj is BluetoothDeviceItem item)
            {
                return Id == item.Id;
            }
            return false;
        }

        public override int GetHashCode()
        {
            return Id.GetHashCode();
        }
    }
}
