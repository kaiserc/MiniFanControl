# Community Fan Curve Library (`profiles/curves/`)

This directory holds curated, versioned (`schemaVersion: 1`) fan curve presets that you can import directly into **MiniFanControl** in 1 click (**Fan Curve toolbar → `⬇ Import`** or **Tools & Drivers ▾ → Import Fan Curve from JSON File...**).

## Automatic Anti-Stall Safety Clamping
Every mini PC blower has a slightly different physical minimum spin-up PWM floor (e.g., `14%` on one NucBox K12 vs. `24%` on another unit). Whenever you import a shared curve JSON file, **MiniFanControl** automatically:
1. Validates the schema strictly (`SimpleJson.ParseFlatObjectStrict`, 64 KB cap, no unknown or duplicate keys).
2. Sorts points monotonically by temperature and enforces non-decreasing fan duty.
3. **Clamps every non-zero duty point up to your local machine's calibrated anti-stall floor** (`ApuMinSpinPct` / `SysMinSpinPct`) so a shared curve from another system can never stall your fans.
4. Keeps the **≥90 °C emergency thermal throttling tripwire** armed at all times.

## Sharing Your Curve
1. Tune or Auto-Tune your curve in **MiniFanControl**, then click **`⬆ Export`** in the Fan Curve toolbar (or **Tools & Drivers ▾ → Export Active Curve to JSON File...**).
2. Drop the resulting `.json` file into `profiles/curves/` and verify it locally:
   ```powershell
   .\minifan-helper.exe validate-curves
   ```
3. Open a Pull Request or share it in [GitHub Discussions](https://github.com/kaiserc/MiniFanControl/discussions)!
