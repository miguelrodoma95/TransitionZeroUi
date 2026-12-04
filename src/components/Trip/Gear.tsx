import { useEffect, useState } from "react";
import type { FormEvent } from "react";
import { Link } from "react-router-dom";
import { mergeClasses } from "@fluentui/react-components";
import { AuthApiError, getAuthErrorMessage } from "../../services/authService";
import { createGear, deleteGear, getGear, seedGear, updateGear } from "../../services/gearService";
import type { GearItem } from "../../services/gearService";
import { getRace } from "../../services/raceCatalog";
import type { Trip } from "../../services/tripsService";
import type { Discipline } from "../../types";
import { useTripStyles } from "./Trip.styles";
import { SharedDropdown } from "../SharedDropdown/SharedDropdown";

const categories: Record<Discipline | "generic", string[]> = {
  run: ["Race Kit", "Nutrition", "Clothing", "Documents", "Health & Care"],
  triathlon: ["Swim", "Bike", "Run", "Nutrition", "Transition", "Documents"],
  hyrox: ["Race Kit", "Nutrition", "Clothing", "Documents", "Health & Care"],
  cycling: ["Bike", "Kit", "Nutrition", "Documents", "Clothing"],
  swim: ["Swim", "Clothing", "Nutrition", "Documents", "Health & Care"],
  generic: ["Race Kit", "Nutrition", "Clothing", "Documents", "Health & Care"],
};

export function Gear({ trip, overview }: { trip: Trip; overview: boolean }) {
  const styles = useTripStyles();
  const [items, setItems] = useState<GearItem[] | null>(null);
  const [discipline, setDiscipline] = useState<Discipline | "generic" | null>(trip.raceId ? null : "generic");
  const [categoryError, setCategoryError] = useState("");
  const [error, setError] = useState("");
  const [revision, setRevision] = useState(0);
  const [editing, setEditing] = useState<GearItem | "new" | null>(null);
  const [category, setCategory] = useState("");
  const [addingCategory, setAddingCategory] = useState(false);
  const [categoryName, setCategoryName] = useState("");
  const [newCategoryError, setNewCategoryError] = useState("");
  const [confirming, setConfirming] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [pending, setPending] = useState<string[]>([]);

  const beginEditing = (item: GearItem | "new") => {
    setEditing(item); setCategory(item === "new" ? "" : item.category);
    setAddingCategory(false); setCategoryName(""); setNewCategoryError("");
    setConfirming(null); setError("");
  };

  useEffect(() => {
    const controller = new AbortController();
    setItems(null); setError("");
    getGear(trip.id, controller.signal)
      .then((value) => { if (!controller.signal.aborted) setItems(value); })
      .catch((failure: unknown) => { if (!controller.signal.aborted) setError(getAuthErrorMessage(failure)); });
    return () => controller.abort();
  }, [trip.id, revision]);

  useEffect(() => {
    if (overview) return;
    if (!trip.raceId) {
      setDiscipline("generic"); setCategoryError("");
      return;
    }
    const controller = new AbortController();
    setDiscipline(null); setCategoryError("");
    getRace(trip.raceId, controller.signal)
      .then((race) => { if (!controller.signal.aborted) setDiscipline(race.discipline); })
      .catch((failure: unknown) => { if (!controller.signal.aborted) setCategoryError(getAuthErrorMessage(failure)); });
    return () => controller.abort();
  }, [trip.raceId, overview]);

  const save = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!editing || busy) return;
    if (addingCategory) { setNewCategoryError("Add or cancel the new category before saving."); return; }
    const data = new FormData(event.currentTarget);
    const input = { name: String(data.get("name") ?? "").trim(), category: String(data.get("category") ?? "").trim() };
    if (!input.name || !input.category) { setError("Enter a name and category."); return; }
    setBusy(true); setError("");
    try {
      const saved = editing === "new" ? await createGear(trip.id, input) : await updateGear(trip.id, editing.id, input);
      setItems((current) => current && (editing === "new" ? [...current, saved] : current.map((item) => item.id === saved.id ? saved : item)));
      setEditing(null);
    } catch (failure: unknown) { setError(getAuthErrorMessage(failure)); }
    finally { setBusy(false); }
  };
  const toggle = async (item: GearItem) => {
    if (pending.includes(item.id)) return;
    setPending((current) => [...current, item.id]); setError("");
    setItems((current) => current?.map((entry) => entry.id === item.id ? { ...entry, isChecked: !item.isChecked } : entry) ?? null);
    try {
      const saved = await updateGear(trip.id, item.id, { isChecked: !item.isChecked });
      setItems((current) => current?.map((entry) => entry.id === item.id ? saved : entry) ?? null);
    } catch (failure: unknown) {
      setItems((current) => current?.map((entry) => entry.id === item.id ? { ...entry, isChecked: item.isChecked } : entry) ?? null);
      setError(getAuthErrorMessage(failure));
    } finally { setPending((current) => current.filter((id) => id !== item.id)); }
  };
  const remove = async () => {
    if (!confirming || busy) return;
    setBusy(true); setError("");
    try {
      await deleteGear(trip.id, confirming);
      setItems((current) => current?.filter((item) => item.id !== confirming) ?? null);
      setConfirming(null);
    } catch (failure: unknown) { setError(getAuthErrorMessage(failure)); }
    finally { setBusy(false); }
  };
  const seed = async () => {
    if (busy) return;
    setBusy(true); setError("");
    try { setItems(await seedGear(trip.id)); }
    catch (failure: unknown) {
      if (failure instanceof AuthApiError && failure.status === 409) setRevision((value) => value + 1);
      else setError(getAuthErrorMessage(failure));
    } finally { setBusy(false); }
  };

  if (!items) return error ? <div role="alert">{error} <button type="button" className={styles.link} onClick={() => setRevision((value) => value + 1)}>Try again</button></div> : <p role="status">Loading gear...</p>;
  const checked = items.filter((item) => item.isChecked).length;
  const summary = items.length === 0 ? "No gear list yet" : checked === items.length ? "All packed" : `${checked} of ${items.length} packed`;
  if (overview) return <section className={mergeClasses(styles.panel, styles.travelSection)}>
    <div className={styles.sectionHeader}><h2>Gear</h2><Link className={styles.link} to={`/trips/${trip.id}/gear`}>View</Link></div>
    <p className={styles.note}>{summary}</p>
  </section>;

  const suggestions = [...new Set([...(discipline ? categories[discipline] : []), ...items.map((item) => item.category)])];
  const categoryChoices = category && !suggestions.includes(category) ? [...suggestions, category] : suggestions;
  const groups = new Map<string, GearItem[]>();
  for (const item of [...items].sort((a, b) => a.creationOrder - b.creationOrder)) {
    const group = groups.get(item.category) ?? [];
    group.push(item); groups.set(item.category, group);
  }
  const form = (value: GearItem | "new") => <form className={mergeClasses(styles.fields, styles.editForm)} onSubmit={(event) => { void save(event); }}>
    <div className={styles.field}><label htmlFor="gear-name">Name</label><input id="gear-name" name="name" required maxLength={120} defaultValue={value === "new" ? "" : value.name} /></div>
    <div className={styles.field}>
      <label htmlFor={addingCategory ? "gear-new-category" : "gear-category"}>{addingCategory ? "Category name" : "Category"}</label>
      {addingCategory ? <>
        <input id="gear-new-category" maxLength={60} value={categoryName} autoFocus onChange={(event) => { setCategoryName(event.target.value); setNewCategoryError(""); }} />
        {newCategoryError && <p className={styles.error} role="alert">{newCategoryError}</p>}
        <div className={styles.actions}>
          <button type="button" className={styles.button} onClick={() => {
            const name = categoryName.trim();
            if (!name) { setNewCategoryError("Enter a category name."); return; }
            setCategory(name); setAddingCategory(false); setCategoryName(""); setNewCategoryError("");
          }}>Add category</button>
          <button type="button" className={styles.link} onClick={() => { setAddingCategory(false); setCategoryName(""); setNewCategoryError(""); }}>Cancel</button>
        </div>
      </> : <SharedDropdown id="gear-category" name="category" required value={category} placeholder="Select a category"
        options={categoryChoices.map((choice) => ({ value: choice, label: choice }))} onChange={setCategory}
        action={{ label: "+ New category…", onSelect: () => { setAddingCategory(true); setCategoryName(""); setNewCategoryError(""); } }} />}
    </div>
    <div className={styles.actions}><button className={styles.button} type="submit" disabled={busy}>{busy ? "Saving..." : "Save"}</button><button className={styles.link} type="button" disabled={busy} onClick={() => { setEditing(null); setError(""); }}>Cancel</button></div>
  </form>;

  return <section className={mergeClasses(styles.panel, styles.travelSection)}>
    <div className={styles.sectionHeader}><h2>Gear</h2><button type="button" className={styles.link} onClick={() => beginEditing("new")}>+ Add item</button></div>
    {categoryError && <p role="status" className={styles.note}>Could not load race category suggestions: {categoryError}</p>}
    {error && <p role="alert" className={styles.error}>{error}</p>}
    {items.length > 0 ? <div className={styles.gearProgress}>
      <p>{summary}</p><progress value={checked} max={items.length} aria-label="Gear packed" />
    </div> : <div className={styles.gearEmpty}>
      <p>No gear list yet.</p><button className={styles.button} type="button" disabled={busy} onClick={() => { void seed(); }}>Start from the template</button>
      <p className={styles.note}>Pre-fill a starter list for this race — you can edit everything.</p>
    </div>}
    {editing === "new" && form(editing)}
    {[...groups].map(([category, entries]) => <section key={category} className={styles.gearGroup}>
      <h3>{category}</h3>
      {entries.map((item) => <div key={item.id} className={styles.gearRow}>
        <label className={mergeClasses(styles.gearLabel, item.isChecked && styles.gearChecked)}>
          <input type="checkbox" checked={item.isChecked} disabled={pending.includes(item.id) || busy} onChange={() => { void toggle(item); }} />
          <span>{item.name}</span>
        </label>
        {confirming === item.id ? <div className={styles.actions}><span>Delete this item?</span><button className={styles.deleteLink} type="button" disabled={busy} onClick={() => { void remove(); }}>Delete</button><button className={styles.link} type="button" disabled={busy} onClick={() => setConfirming(null)}>Cancel</button></div>
          : <div className={styles.actions}><button className={styles.link} type="button" disabled={pending.includes(item.id) || busy} onClick={() => beginEditing(item)}>Edit</button><button className={styles.deleteLink} type="button" disabled={pending.includes(item.id) || busy} onClick={() => { setConfirming(item.id); setEditing(null); setError(""); }}>Remove</button></div>}
        {editing !== "new" && editing?.id === item.id && form(editing)}
      </div>)}
    </section>)}
  </section>;
}
