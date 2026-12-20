import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:khan_baba_general_store/motion/motion_widgets.dart';

void main() {
  testWidgets('hold-to-confirm cancels early release and executes after full hold', (tester) async {
    var confirmed = 0;
    await tester.pumpWidget(MaterialApp(home: Scaffold(
      body: HoldToConfirmButton(label: 'Delete', onConfirmed: () => confirmed++),
    )));
    final target = find.text('Hold: Delete');
    final early = await tester.startGesture(tester.getCenter(target));
    await tester.pump(const Duration(milliseconds: 350));
    await early.up();
    await tester.pump(const Duration(milliseconds: 300));
    expect(confirmed, 0);

    final full = await tester.startGesture(tester.getCenter(target));
    await tester.pump(const Duration(milliseconds: 1100));
    await tester.pump();
    expect(confirmed, 1);
    await full.up();
    await tester.pump();
  });

  testWidgets('action progress button offers retry after failure', (tester) async {
    var attempts = 0;
    await tester.pumpWidget(MaterialApp(home: Scaffold(
      body: ActionProgressButton(
        label: 'Sync',
        action: () async {
          attempts++;
          if (attempts == 1) throw StateError('offline');
        },
      ),
    )));
    await tester.tap(find.text('Sync'));
    await tester.pump();
    await tester.pumpAndSettle();
    expect(find.text('Retry'), findsOneWidget);
    await tester.tap(find.text('Retry'));
    await tester.pump();
    await tester.pump(const Duration(milliseconds: 600));
    expect(attempts, 2);
    expect(find.text('Sync'), findsOneWidget);
  });

  testWidgets('toggle squash emits the requested state', (tester) async {
    bool? value;
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: ToggleSquashSwitch(
      value: false, onChanged: (next) => value = next,
    ))));
    await tester.tap(find.byType(ToggleSquashSwitch));
    expect(value, isTrue);
  });

  testWidgets('tab pill glide changes selected tab without losing tap response', (tester) async {
    var selected = 0;
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: StatefulBuilder(
      builder: (context, setState) => TabPillGlide(
        labels: const ['Sales', 'Inventory', 'Khata'],
        selectedIndex: selected,
        onSelected: (next) => setState(() => selected = next),
      ),
    ))));
    await tester.tap(find.text('Inventory'));
    await tester.pump(const Duration(milliseconds: 180));
    expect(selected, 1);
  });

  testWidgets('skeleton handoff reveals loaded content', (tester) async {
    await tester.pumpWidget(const MaterialApp(home: Scaffold(body: SkeletonHandoff(
      loading: false, child: Text('Loaded inventory'),
    ))));
    await tester.pumpAndSettle();
    expect(find.text('Loaded inventory'), findsOneWidget);
  });

  testWidgets('liquid heart reports favorite toggle', (tester) async {
    bool? favorite;
    await tester.pumpWidget(MaterialApp(home: Scaffold(body: LiquidHeartButton(
      selected: false, onChanged: (value) => favorite = value,
    ))));
    await tester.tap(find.byTooltip('Favorite'));
    await tester.pump(const Duration(milliseconds: 700));
    expect(favorite, isTrue);
  });

  testWidgets('search expand reveals input without taking scanner focus until requested', (tester) async {
    await tester.pumpWidget(MaterialApp(home: Scaffold(
      body: SearchExpand(onChanged: (_) {}, onSubmitted: (_) {}),
    )));
    expect(find.byType(TextField), findsNothing);
    await tester.tap(find.byTooltip('Search item'));
    await tester.pumpAndSettle();
    expect(find.byType(TextField), findsOneWidget);
  });
}
