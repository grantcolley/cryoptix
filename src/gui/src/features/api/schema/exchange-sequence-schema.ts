import { z } from "zod";

// Exchange sequence numbers are .NET longs and may exceed JS's safe integer
// range. They are display metadata only; never use them for exact comparisons.
export const ExchangeSequenceSchema = z.number().refine(Number.isInteger, {
  message: "Expected an integer exchange sequence number",
});
