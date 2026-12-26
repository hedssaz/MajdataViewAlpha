namespace MajdataMac.Compat;

public static class ListItemEvents
{
    extension(ListBoxItem item)
    {
        public EventHook<RoutedEventHandler> Selected
        {
            get => new(handler => item.PropertyChanged += (_, e) =>
                {
                    if (e.Property == ListBoxItem.IsSelectedProperty && item.IsSelected) handler(item, new RoutedEventArgs());
                }, _ => throw new NotSupportedException("Selected cannot be removed."));
            set { }
        }
    }
}
