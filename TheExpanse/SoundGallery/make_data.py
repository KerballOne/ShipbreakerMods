"""Writes data.js for gallery.html from events.json (made by events.py) plus the hand-picked suggestions below."""
import json, os

here = os.path.dirname(os.path.abspath(__file__))
events = json.load(open(os.path.join(here, 'events.json')))
nodes = json.load(open(os.path.join(here, 'nodes.json')))
SEP = chr(92)

# not weapon material: speech, music, flight recorder scenes, state switches
SKIP = ('vo_', 'mus_', 'state_', 'sfx_flightRec', 'fmv', 'speFX_', 'nis_', 'In_HAB')
KEEP = ('vo_player_grunt', 'vo_player_exertion', 'vo_player_death')

# event -> why it might fit. Order = order shown.
CURATED = {
    'PDC': {
        'sfx_mech_tether_launch': 'Short, dry launch thump. Closest thing in the game to a single round.',
        'sfx_mech_demoCharge_detonator_trigger_pull': 'Mechanical trigger click; a layer under a burst, or the first round.',
        'sfx_dejoint_phys_gen_tiny': 'Tiny metal snap, 16 variations: repeats well at 20 a second.',
        'sfx_dejoint_phys_gen_small': 'Slightly heavier snap.',
        'sfx_dejoint_phys_gen_medium': 'Punchier metal crack, 23 variations.',
        'sfx_mech_grapple_launch': 'Energy launch with a metallic edge.',
        'sfx_mech_grapple_yank_success': 'Hard short kick.',
        'sfx_mech_hands_push': 'Soft thud; low layer.',
        'sfx_dejoint_elec_spark': 'Electric snap; good as the hit spark.',
        'sfx_hazard_elec_spark_cutter_durability': 'Spark bursts, 18 variations; hit sparks.',
        'sfx_powerGenerator_ricochet': 'Ricochet with a bass thump: rounds glancing off hull.',
        'sfx_phys_cutPiece_metal_light_impact': 'Light metal hit: rounds landing on plating.',
        'sfx_phys_cutPiece_metal_heavy_impact': 'Heavy metal hit.',
        'sfx_dirtyAir_impact_s_body': 'Small pattering impacts.',
        'sfx_dirtyAir_impact_m_visor': 'Sharper debris tick.',
        'sfx_mech_splitsaw_amb_start': 'Motor spin-up and run (loop): the barrel motor while the trigger is held.',
        'sfx_mech_splitsaw_amb_stop': 'Motor winding down: cease fire.',
        'sfx_mech_splitsaw_cut': 'Continuous buzz (loop): a brrrt without separate rounds.',
        'sfx_mech_cutter_durability_fan_start': 'Fan whirr (loop): turret idle or cooling.',
        'sfx_mech_splitsaw_rotate': 'Quick servo turn: turret slewing.',
        'sfx_hud_radiation_geiger_click_loop': 'Fast clicking loop: a dry, distant rattle.',
        'sfx_mech_tether_noAmmo': 'Empty click: out of ammunition.',
        'sfx_mech_demoCharge_detonate_dryfire': 'Dry fire click: out of ammunition, or feed broken.',
    },
    'Torpedo': {
        'sfx_airlock_door_opening': 'Heavy door opening: the tube door.',
        'sfx_airlock_door_closing': 'And closing.',
        'sfx_env_airlockDoor_Seq': 'Full door sequence, 2.7 s.',
        'sfx_anim_airlock_lever': 'Lever throw with a clunk.',
        'sfx_extraction_mechanical_short': 'Short mechanical ratchet: torpedo sliding off the tray.',
        'sfx_extraction_mechanical_long': 'Longer ratchet, 3.7 s: full reload.',
        'sfx_extraction_mechanical_short_success': 'Locking clunk: loaded.',
        'sfx_extraction_mechanical_long_success': 'Bigger locking clunk.',
        'sfx_thruster_extraction_cap_release': 'Cap popping off: clamps letting go.',
        'sfx_thruster_extraction_success': 'Heavy release with a hiss, 5.9 s.',
        'sfx_polaris_thruster_clamp_cut': 'Big clamp letting go, 7.5 s.',
        'sfx_dejoint_phys_canister_large': 'Large canister coming loose: torpedo leaving the tube.',
        'sfx_dejoint_phys_canister_medium': 'Medium canister.',
        'sfx_dejoint_phys_gen_large': 'Heavy metal release, 18 variations.',
        'sfx_mech_demoCharge_place': 'Magnetic clamp-on: torpedo seating in the tube.',
        'sfx_mech_demoCharge_joint': 'Latch engaging.',
        'sfx_fuel_vent_handle': 'Handle turn with a clank.',
        'sfx_flush_switch_valve': 'Valve and gas flush, 4.2 s: tube purge.',
        'sfx_obj_atmosphereRegulator_interact': 'Machine cycling, 2 s.',
        'sfx_phys_container_metal_large_impact': 'Large hollow container hit: tray dropping a torpedo.',
        'sfx_phys_container_shipping_XL_impact': 'Very large hollow hit.',
        'sfx_env_hoist': 'Hoist motor (loop): tray feed running.',
        'sfx_nacelle_pipe_venting': 'Long gas vent, 9.4 s: cold-gas eject.',
        'sfx_fuel_vent_gas': 'Gas venting: the eject puff.',
        'sfx_door_decompression_start': 'Air blasting out: eject.',
        'sfx_thruster_extraction_start': 'Thruster firing up: the torpedo drive lighting.',
        'sfx_polaris_undocking': 'Big ship thrusters: drive burn (loop).',
        'sfx_hazard_pipe_ignition': 'Ignition whoomph: drive light-off.',
        'sfx_mech_demoCharge_explo': 'Demo charge blast: detonation.',
        'sfx_hazard_fuelx_explo': 'Fuel explosion: detonation, bigger.',
        'sfx_hazard_flame_explo': 'Flame explosion.',
        'Reactor_Explosion_small': 'Reactor blast layers (riser, hit, rumble, tails): the big one.',
    },
    'Rail gun': {
        'sfx_railGate_start': 'The rail gate\'s own 10 s warm-up. The real thing, but long for a 1 s charge.',
        'sfx_railGate_step2': 'The rail gate firing, with suit interference hits layered on.',
        'sfx_mech_grapple_push_charge_start': 'Charge whine rising (loop): the 1 s charge.',
        'sfx_mech_grapple_push': 'Energy discharge kick: the shot, small.',
        'sfx_hazard_elec_explo': 'Electrical explosion, 42 layers: the shot, big.',
        'sfx_env_hazard_elec_arc': 'Arc crack, 18 variations: muzzle arcing.',
        'sfx_mech_tether_electrified': 'Short electric zap.',
        'sfx_hazard_cryo_explo': 'Cold, sharp blast: a cleaner shot.',
        'sfx_decomp_stage_3': 'Single hard slam, 0.9 s.',
        'sfx_mech_demoCharge_detonationSequence_start': 'Rising arming tone (loop): charging.',
        'sfx_mech_demoCharge_armed_start': 'Armed hum (loop): held at full charge.',
        'sfx_mech_scalpel_cut_start': 'Beam hum (loop): capacitors holding.',
        'sfx_mech_cutter_overheat': 'Overheat hiss, 6 s: reload cool-down.',
        'sfx_mech_scalpel_amb_stop': 'Power winding down, 4 s: after the shot.',
        'sfx_powerGenerator_powerDown': 'Generator spinning down, 7.2 s: reload.',
        'sfx_ECU_powerDown': 'Deep power-down, 9.7 s.',
        'sfx_electric_cable_power_down': 'Quick power drop, 0.6 s.',
        'sfx_player_suit_startup': 'Systems powering up, 6 s: reload finishing.',
        'sfx_mech_thruster_ready': 'Short ready chirp: READY.',
        'sfx_powerGenerator_breaker_beep_safe': 'Single beep: READY.',
        'sfx_powerGenerator_breaker_beep_unsafe': 'Warning beep: fully charged, FIRE.',
        'sfx_furnace_god_start': 'Huge low roar (loop): very heavy shot tail.',
        'sfx_crushing_start': 'Hull groaning (loop): recoil through the ship.',
    },
    'Reactor': {
        # pulse
        'sfx_env_powerGenerator': 'Generator hum (loop): the hum the reactor uses today.',
        'sfx_env_heatSink': 'Heat sink drone (loop): a hotter, harsher bed for the plasma.',
        'sfx_env_powerCell_large': 'Large power cell hum (loop): deep and steady.',
        'sfx_env_ECU': 'Control unit hum (loop): cleaner, more electronic.',
        'sfx_env_hazard_elec_idle': 'Electric crackle (loop): plasma arcing between pulses.',
        'sfx_env_hazard_flame_heat_furnace_prox': 'Furnace heat roar (loop): the ball close up.',
        'sfx_env_wasteDisposal_furnace': 'Furnace burn (loop).',
        'sfx_decomp_stage_3': 'Single hard slam, 0.9 s: one thump per pulse.',
        'sfx_env_hazard_radiation_spawn': 'Radiation swell, 24 layers: a pulse with a hiss.',
        'sfx_player_damage_rad': 'Radiation tick-burst, 2.4 s: a pulse you feel.',
        'sfx_hud_radiation_geiger_click_loop': 'Geiger clicks (loop): faster as it goes off balance.',
        'sfx_phys_obj_heat_sink_impact': 'Heavy metal ring, 21 variations: the housing knocking on each pulse.',
        # escalate
        'sfx_powerGenerator_breaker_beep_unsafe': 'Warning beep, 0.3 s: the beep used today.',
        'sfx_hud_alert_hazard_close': 'Hazard alarm (loop): the game\'s own danger tone.',
        'sfx_hud_alert_boundary_warning': 'Boundary warning (loop): softer alarm for the first levels.',
        'sfx_hud_alert_boundary_danger': 'Boundary danger (loop): the harder version for the last level.',
        'sfx_hud_durability_threshold_warning': 'Three-note warning, 3.2 s: one per level gained.',
        'sfx_polaris_thruster_release_alarm': 'Ship klaxon, 10.5 s: a real alarm for going unstable.',
        'sfx_polaris_thruster_clamp_cut_final_alarm': 'Final alarm, 10.8 s: the last level before it goes.',
        'sfx_hud_alert_shift_countdown': 'Countdown beeps, 9.3 s: the last seconds.',
        'sfx_mech_demoCharge_detonationSequence_start': 'Rising arming tone (loop): building toward the next level.',
        'sfx_hazard_pipe_ignition': 'Ignition whoomph, 2 s: the plasma jumping a level.',
        'sfx_env_hazard_elec_arc': 'Arc crack, 18 variations: a stinger on each step up.',
        'sfx_mech_cutter_overheat': 'Overheat hiss, 6 s: running hot.',
        # overload / meltdown
        'Reactor_Explosion_small': 'The game\'s reactor blast in layers (riser, low hit, rumble, tails, ring-out).',
        'sfx_hazard_fuelx_explo': 'Fuel explosion, 24 layers: big and dirty.',
        'sfx_hazard_elec_explo': 'Electrical explosion, 42 layers: a discharge more than a fireball.',
        'sfx_railGate_step2': 'The rail gate firing: an enormous energy release.',
        'sfx_furnace_god_start': 'Huge low roar (loop): the seconds before it goes.',
        'sfx_crushing_start': 'Hull groaning (loop): the ship coming apart around it.',
        'sfx_decomp_stage_1': 'Violent decompression build-up, 51 layers: everything shaking loose.',
        'sfx_player_death_radiation': 'Radiation death sting: too late.',
        # shutdown
        'sfx_powerGenerator_powerDown': 'Generator spinning down, 7.2 s: a clean shutdown.',
        'sfx_powerGenerator_powerDown_fail': 'Spin-down that stumbles, 10 s: a wrong injector pulled.',
        'sfx_ECU_powerDown': 'Deep power-down, 9.7 s.',
        'sfx_ECU_deactivated': 'Deactivation tail, 8.9 s.',
        'sfx_electric_cable_power_down': 'Quick power drop, 0.6 s: one injector going dark.',
        'sfx_powerGenerator_breakerRemoved': 'Breaker pulled with a spark, 18 variations: one injector off.',
        'sfx_powerGenerator_breaker_beep_safe': 'Single calm beep: step accepted.',
        'sfx_mech_scalpel_amb_stop': 'Beam winding down, 4 s.',
        'sfx_player_suit_shutdown': 'Systems shutting down (loop).',
        'sfx_obj_ui_vendingMachine_shutdown': 'Machine powering off, 2.3 s: small and tidy.',
        'sfx_thruster_extraction_dissipation': 'Energy bleeding away, 5 s: the plasma dying out.',
        'sfx_env_hazard_radiation_disperse': 'Radiation dispersing, 2.5 s: the all-clear.',
        'sfx_fuel_vent_success': 'Long vent and settle, 14.7 s: lines purged.',
    },
    # loops whose loudness the mod sets from the throttle
    'Engine': {
        'sfx_env_ECU': 'Low synth hum, 135 s (sfx_env_low_hum_synth): the drive at any throttle.',
        'sfx_env_powerGenerator': 'Generator hum (loop): a machine-room drone.',
        'sfx_polaris_undocking': 'Big ship thrusters (loop): a heavy burn.',
        'sfx_thruster_extraction_start': 'Thruster firing up (loop).',
        'sfx_env_thrusterSmall': 'Small thruster running (loop).',
        'sfx_furnace_god_start': 'Huge low roar (loop): full burn.',
        'sfx_env_hoist': 'Motor whine (loop).',
    },
    # loops whose loudness the mod sets from how many RCS jets fire
    'RCS': {
        'sfx_player_suit_sprayed': 'Gas spraying on the suit, 4.2 s loop (sfx_suitSprayed_comboLoop_01): jets puffing.',
        'sfx_player_suit_sprayed_2D': 'The same spray, not placed in space.',
        'sfx_door_decomp_suit_spray': 'Air blasting past, 16 layers.',
        'sfx_mech_thruster_start': 'The suit\'s own thrusters (loop), 245 layers.',
        'sfx_mech_thruster_roll_left_start': 'Suit roll thrusters (loop).',
        'sfx_fuel_vent_gas': 'Gas venting, 11.7 s.',
        'sfx_nacelle_pipe_venting': 'Long gas vent, 9.4 s.',
    },
}

out = []
for name, e in sorted(events.items()):
    # speech is left out, but not the player's own grunts and gasps (hits, burns, shocks): those are sound effects
    if (name.startswith(SKIP) or 'voice' in name.lower()) and not name.startswith(KEEP):
        continue
    # the sound object that plays this one file by itself under this event (for the mod's [Sounds] settings)
    node = {}
    for obj, fid, _ in nodes.get(name, []):
        node.setdefault(fid, obj)
    files = [[f[0], f[1].split(SEP)[-1].replace('.wav', ''), f[2].replace('SFX_Media_', ''), node.get(f[0], 0)] for f in e['files']]
    files.sort(key=lambda f: f[1])
    out.append({'n': name, 'loop': e.get('type') == 'Infinite', 'max': e.get('max', 0), 'f': files})

missing = [k for group in CURATED.values() for k in group if k not in {e['n'] for e in out}]
if missing:
    raise SystemExit('curated names not in the game: ' + ', '.join(missing))
ids = sorted({f[0] for e in out for f in e['f']})
json.dump(ids, open(os.path.join(here, 'needed.json'), 'w'))
with open(os.path.join(here, 'data.js'), 'w', encoding='utf-8') as fh:
    fh.write('const EVENTS = ' + json.dumps(out, separators=(',', ':')) + ';\n')
    fh.write('const CURATED = ' + json.dumps(CURATED, indent=1) + ';\n')
print(len(out), 'events,', len(ids), 'sound files to convert;', {k: len(v) for k, v in CURATED.items()}, 'suggested')
