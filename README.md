# .NET MAUI on Windows: `CollectionView.ScrollTo` can stop at the wrong row

A test app that measures where `CollectionView.ScrollTo(index, position: ScrollToPosition.Start, animate: false)` leaves the list on Windows, and compares it with a plain WinUI `ListView` in the same app.

It uses the `ListView`-based `CollectionViewHandler`, the Windows default in .NET MAUI 10. .NET MAUI 11 uses `CollectionViewHandler2` by default, which this app doesn't measure.

## Results with .NET MAUI 11.0.20

Each scroll starts as soon as the last one is done, without a pause.

| List | Run | Missed |
|---|---|---|
| `CollectionView`, rows of one height | [51864295962](https://github.com/TheCodeTraveler/maui-windows-scrollto-repro/actions/runs/51864295962) | 59 of 574 |
| `CollectionView`, rows of two heights | [51864295962](https://github.com/TheCodeTraveler/maui-windows-scrollto-repro/actions/runs/51864295962) | 43 of 777 |
| `CollectionView`, `ShowsScrollingPlaceholders = false` on the platform `ListView` | [51865740549](https://github.com/TheCodeTraveler/maui-windows-scrollto-repro/actions/runs/51865740549) | 0 of 2,765 |
| Plain WinUI `ListView`, rows of one height, `MinHeight="0"` | [51864295962](https://github.com/TheCodeTraveler/maui-windows-scrollto-repro/actions/runs/51864295962) | 62 of 560 |

With a pause of 100 ms or more between scrolls, the `CollectionView` never missed. A second `ScrollTo` repaired every miss.

## Cause

The plain WinUI `ListView` misses too, so the cause is in WinUI: [microsoft/microsoft-ui-xaml#13713](https://github.com/microsoft/microsoft-ui-xaml/issues/13713). The WinUI-only repro is [winui-listview-scrollintoview-repro](https://github.com/TheCodeTraveler/winui-listview-scrollintoview-repro).
