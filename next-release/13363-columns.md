## What looks, behaves or costs differently

- A walking map that is derived again asks the Engine only about the ground that has changed (#13363). Until now it forgot all that it knew, and with many fires, wards or other zones on it nearly every column was asked about once more. In a test with 120 zones on 38 by 38 m, where one crate moves, a derivation with its zones takes 2.6 ms instead of 20 ms. Whoever works on `WalkGrid.Column` or `GridCells.Column` in a part of their own gains as much. Ground beyond the grid's box is still asked about anew each time. Games have to change nothing.
