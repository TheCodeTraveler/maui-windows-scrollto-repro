# Windows: `CollectionView.ScrollTo` can stop past the requested row

Work in progress: this app measures which part of the stack causes it. It scrolls a list to the same rows again and again, and counts how often the requested row does not end up at the top:

- `native-*`: a plain WinUI `ListView` (`ScrollIntoView(item, ScrollIntoViewAlignment.Leading)`)
- `maui-uniform`, `maui-mixed`: a .NET MAUI `CollectionView` with `CollectionViewHandler`
- `maui-cv2`: a .NET MAUI `CollectionView` with `CollectionViewHandler2`

The results are in the logs of the [workflow runs](../../actions).
