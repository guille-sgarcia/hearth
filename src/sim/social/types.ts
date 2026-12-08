/** Directional feelings. Each way of a pair is its own row. */
export const FEELINGS = [
  "friendship",
  "trust",
  "respect",
  "attraction",
  "familiarity",
  "closeness",
  "resentment",
] as const;

export type FeelingId = (typeof FEELINGS)[number];

export type DirectedFeelings = {
  from: string;
  to: string;
} & Record<FeelingId, number>;

export type KinKind = "sibling" | "parent" | "child" | "partner";

export type KinLink = {
  a: string;
  b: string;
  kind: KinKind;
};

/** A rumor of work. Knowing it is social. It does not hire anyone or move money. */
export type Opening = {
  id: string;
  place: string;
  detail: string;
  knownBy: string[];
};

export type NewsKind = "fight" | "opening";

export type NewsItem = {
  id: string;
  kind: NewsKind;
  text: string;
  /** People the news is about, the one who started it first. */
  about: string[];
  fromId: string;
  heardBy: string[];
  /** Set when the news is an opening, so it can be passed on. */
  openingId?: string;
  minute: number;
  day: number;
};

export type TalkMode = "stand" | "sit" | "eat" | "walk";

export type TalkTone = "chat" | "confide" | "joke" | "kind" | "fight" | "apology" | "opening" | "meal" | "walk" | "sit";

/** People talking as one group. They share a center and a slot each. */
export type Conversation = {
  id: string;
  memberIds: string[];
  center: { x: number; z: number };
  story: number;
  mode: TalkMode;
  tone: TalkTone;
  remaining: number;
  /** Bumped when the ring is laid out again, so people walk to the new slots once. */
  revision: number;
  /** Who keeps their own route while the group walks. */
  leadId: string | null;
  startedBy: string;
  focusId: string;
  slots: { id: string; x: number; z: number }[];
};

/** What was asked, and how it landed. Tomorrow reads this. */
export type SocialMark = {
  day: number;
  from: string;
  to: string;
  offerId: string;
  result: "accepted" | "refused" | "changed";
  /** The offer that replaced this one, when it was changed. */
  instead?: string;
};

/** A conversation that finished. The next day, the people in it still feel it. */
export type GatheringMark = {
  day: number;
  memberIds: string[];
  tone: TalkTone;
};

export type Society = {
  feelings: DirectedFeelings[];
  kin: KinLink[];
  openings: Opening[];
  news: NewsItem[];
  groups: Conversation[];
  marks: SocialMark[];
  gatherings: GatheringMark[];
  nextId: number;
};
